// Medições de rede. Só faz pings e pedidos HTTPS leves; não toca no jogo nem muda nada no Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DangerousConnection
{
    static class Jogo
    {
        public const string Processo = "PiratesEmpire";
        public const string Host = "play.piratesempire.net";
        public const int Porta = 8443;
        public static string PastaDeLogs = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            @"AppData\LocalLow\Leviaworks\PiratesEmpire\logs");
    }

    /// <summary>Texto nos dois idiomas, escolhido na hora de mostrar.</summary>
    struct Txt
    {
        public readonly string Pt, En;
        public Txt(string pt, string en) { Pt = pt; En = en; }
        public override string ToString() { return L.Ingles ? En : Pt; }
    }

    static class L
    {
        public static volatile bool Ingles =
            System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "pt";
        public static string T(string pt, string en) { return Ingles ? en : pt; }
    }

    struct Resumo
    {
        public int Total, Boas;
        public double Mediana, Oscilacao, Base; // Base = ping quando está tudo bem (10% mais baixos)
        public double Falhas { get { return Total == 0 ? 0 : 100.0 * (Total - Boas) / Total; } }
    }

    /// <summary>Amostras recentes e totais da sessão. Valor negativo = sem resposta.</summary>
    class Historico
    {
        readonly List<KeyValuePair<DateTime, double>> lista = new List<KeyValuePair<DateTime, double>>();
        readonly int limite;
        double soma;
        public int Total { get; private set; }
        public int Boas { get; private set; }
        public double Menor { get; private set; }
        public double Maior { get; private set; }
        public double Media { get { lock (lista) return Boas == 0 ? -1 : soma / Boas; } }
        public double Falhas { get { return Total == 0 ? 0 : 100.0 * (Total - Boas) / Total; } }

        public Historico(int limite) { this.limite = limite; Menor = -1; Maior = -1; }

        public void Juntar(double ms)
        {
            lock (lista)
            {
                lista.Add(new KeyValuePair<DateTime, double>(DateTime.UtcNow, ms));
                if (lista.Count > limite) lista.RemoveAt(0);
                Total++;
                if (ms < 0) return;
                Boas++; soma += ms;
                if (Menor < 0 || ms < Menor) Menor = ms;
                if (ms > Maior) Maior = ms;
            }
        }

        public List<KeyValuePair<DateTime, double>> Desde(double segundos)
        {
            DateTime corte = DateTime.UtcNow.AddSeconds(-segundos);
            lock (lista) return lista.Where(a => a.Key >= corte).ToList();
        }

        public Resumo Resumir(double segundos)
        {
            var todas = Desde(segundos);
            var ok = todas.Where(a => a.Value >= 0).Select(a => a.Value).ToList();
            var r = new Resumo { Total = todas.Count, Boas = ok.Count, Mediana = -1, Oscilacao = -1, Base = -1 };
            if (ok.Count > 0)
            {
                var ordem = ok.OrderBy(v => v).ToList();
                r.Mediana = ordem[ordem.Count / 2];
                r.Base = ordem[ordem.Count / 10];
            }
            if (ok.Count > 1)
            {
                double s = 0;
                for (int i = 1; i < ok.Count; i++) s += Math.Abs(ok[i] - ok[i - 1]);
                r.Oscilacao = s / (ok.Count - 1);
            }
            return r;
        }
    }

    /// <summary>Mantém uma conexão HTTPS aberta e mede a ida e volta de um pedido HEAD.</summary>
    class Sonda
    {
        TcpClient tcp;
        SslStream ssl;
        public string Entrada = "";   // data center da Cloudflare (ex.: GIG)

        public double Medir(IPAddress ip)
        {
            try
            {
                if (ssl == null)
                {
                    Conectar(ip);
                    Pedir();      // o primeiro pedido inclui o custo de abertura; descarta
                    if (ssl == null) Conectar(ip);
                }
                return Pedir();
            }
            catch (Exception e)
            {
                Debug.WriteLine(e);
                Fechar();
                return -1;
            }
        }

        void Conectar(IPAddress ip)
        {
            tcp = new TcpClient(ip.AddressFamily) { NoDelay = true };
            var espera = tcp.BeginConnect(ip, Jogo.Porta, null, null);
            if (!espera.AsyncWaitHandle.WaitOne(4000)) throw new TimeoutException();
            tcp.EndConnect(espera);
            tcp.ReceiveTimeout = tcp.SendTimeout = 4000;
            ssl = new SslStream(tcp.GetStream(), false);
            ssl.AuthenticateAsClient(Jogo.Host, null, SslProtocols.Tls12, false);
        }

        double Pedir()
        {
            byte[] pedido = Encoding.ASCII.GetBytes("HEAD / HTTP/1.1\r\nHost: " + Jogo.Host + ":" + Jogo.Porta +
                "\r\nUser-Agent: DangerousConnection/1\r\nAccept: */*\r\nConnection: keep-alive\r\n\r\n");
            var relogio = Stopwatch.StartNew();
            ssl.Write(pedido);
            ssl.Flush();
            var cab = "";
            var buf = new byte[4096];
            double ms = -1;
            while (cab.IndexOf("\r\n\r\n", StringComparison.Ordinal) < 0)
            {
                int n = ssl.Read(buf, 0, buf.Length);
                if (n <= 0 || cab.Length > 65536) throw new IOException();
                if (ms < 0) ms = relogio.Elapsed.TotalMilliseconds;
                cab += Encoding.ASCII.GetString(buf, 0, n);
            }
            var ray = Regex.Match(cab, @"(?im)^cf-ray:\s*\S+-([A-Z]{3})\s*$");
            if (ray.Success) Entrada = ray.Groups[1].Value;
            // 5xx = a Cloudflare respondeu, mas o servidor do jogo não.
            if (Regex.IsMatch(cab, @"^HTTP/1\.\d 5\d\d")) throw new IOException();
            if (Regex.IsMatch(cab, @"(?im)^connection:\s*close")) Fechar();
            return ms;
        }

        void Fechar()
        {
            try { if (ssl != null) ssl.Close(); } catch { }
            try { if (tcp != null) tcp.Close(); } catch { }
            ssl = null; tcp = null;
        }
    }

    /// <summary>Roteador e tipo de conexão (cabo ou Wi-Fi) que o PC usa para sair para a internet.</summary>
    class RedeLocal
    {
        public IPAddress Roteador;
        public bool WiFi, Achou;

        public static RedeLocal Ler()
        {
            var r = new RedeLocal();
            try
            {
                IPAddress meu;
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect("1.1.1.1", 53); // UDP: só escolhe a rota, não envia nada
                    meu = ((IPEndPoint)s.LocalEndPoint).Address;
                }
                foreach (var placa in NetworkInterface.GetAllNetworkInterfaces())
                {
                    var p = placa.GetIPProperties();
                    if (!p.UnicastAddresses.Any(u => meu.Equals(u.Address))) continue;
                    r.Achou = true;
                    r.WiFi = placa.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                    r.Roteador = p.GatewayAddresses.Select(g => g.Address)
                        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.Any.Equals(a));
                }
            }
            catch (SocketException) { }
            catch (NetworkInformationException) { }
            return r;
        }
    }

    static class Cidades
    {
        static readonly Dictionary<string, string> nomes = new Dictionary<string, string>
        {
            {"GIG","Rio de Janeiro"},{"GRU","São Paulo"},{"FOR","Fortaleza"},{"CWB","Curitiba"},{"POA","Porto Alegre"},
            {"CNF","Belo Horizonte"},{"BSB","Brasília"},{"SSA","Salvador"},{"REC","Recife"},{"FRA","Frankfurt"},
            {"CDG","Paris"},{"MAD","Madri|Madrid"},{"LIS","Lisboa|Lisbon"},{"LHR","Londres|London"},{"AMS","Amsterdã|Amsterdam"},
            {"DUB","Dublin"},{"IAD","Washington"},{"EWR","Nova York|New York"},{"MIA","Miami"},{"ATL","Atlanta"},
            {"ORD","Chicago"},{"CMH","Columbus"},{"DFW","Dallas"},{"IAH","Houston"},{"LAX","Los Angeles"},{"SJC","San Jose"},
            {"SEA","Seattle"},{"DEN","Denver"},{"PHX","Phoenix"},{"BOS","Boston"},{"YYZ","Toronto"},
        };
        public static string Nome(string codigo)
        {
            string n;
            if (string.IsNullOrEmpty(codigo)) return "…";
            if (!nomes.TryGetValue(codigo, out n)) return codigo;
            var p = n.Split('|');
            return p.Length == 1 ? n : L.T(p[0], p[1]);
        }
    }

    static class Tarefa
    {
        public static void Repetir(int intervaloMs, Action passo)
        {
            var t = new Thread(() =>
            {
                while (true)
                {
                    var r = Stopwatch.StartNew();
                    try { passo(); } catch (Exception e) { Debug.WriteLine(e); }
                    Thread.Sleep(Math.Max(100, intervaloMs - (int)r.ElapsedMilliseconds));
                }
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
