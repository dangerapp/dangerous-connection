// Descobre os nós entre o PC e a entrada do jogo (o mesmo princípio do comando "tracert").
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace DangerousConnection
{
    /// <summary>Um equipamento no caminho.</summary>
    class No
    {
        public int Ttl;
        public IPAddress Ip;        // null = existe, mas não responde
        public bool Respondeu;
        readonly Queue<double> ms = new Queue<double>();
        public double Ms { get { return ms.Count == 0 ? -1 : ms.OrderBy(v => v).ElementAt(ms.Count / 2); } }
        public void Juntar(double v) { ms.Enqueue(v); if (ms.Count > 5) ms.Dequeue(); }
        public void Limpar() { ms.Clear(); }
    }

    /// <summary>Nós vizinhos da mesma rede, mostrados juntos na tela.</summary>
    class Trecho
    {
        public Txt Nome;
        public string Dono = "";
        public List<No> Nos = new List<No>();
        public double Ms = -1;
        public Nivel Nivel = Nivel.Bom;
    }

    class Caminho
    {
        const int Maximo = 30;
        public volatile int CorteDeTeste = int.MaxValue; // só para testes: finge que a conexão para neste nó
        readonly object trava = new object();
        readonly List<No> nos = new List<No>();
        readonly Dictionary<string, string> donos = new Dictionary<string, string>();
        bool chegou;

        public void Medir(IPAddress destino)
        {
            int mudos = 0;
            bool fim = false;
            using (var ping = new Ping())
                for (int ttl = 1; ttl <= Maximo && !fim; ttl++)
                {
                    var relogio = Stopwatch.StartNew();
                    PingReply r = null;
                    try { r = ping.Send(destino, 800, new byte[32], new PingOptions(ttl, true)); }
                    catch (PingException) { }
                    // O .NET só informa o tempo quando chega ao destino; nos nós do meio usamos o relógio.
                    double ms = relogio.Elapsed.TotalMilliseconds;
                    bool ok = r != null && ttl <= CorteDeTeste && (r.Status == IPStatus.TtlExpired || r.Status == IPStatus.Success);
                    fim = ok && r.Status == IPStatus.Success;
                    mudos = ok ? 0 : mudos + 1;
                    lock (trava)
                    {
                        while (nos.Count < ttl) nos.Add(new No { Ttl = nos.Count + 1 });
                        var no = nos[ttl - 1];
                        no.Respondeu = ok;
                        if (ok)
                        {
                            if (!r.Address.Equals(no.Ip)) { no.Ip = r.Address; no.Limpar(); }
                            no.Juntar(ms);
                        }
                        if (fim && nos.Count > ttl) nos.RemoveRange(ttl, nos.Count - ttl);
                    }
                    if (mudos < 6) continue;
                    lock (trava) foreach (var resto in nos.Skip(ttl)) resto.Respondeu = false;
                    break;
                }
            List<IPAddress> novos;
            lock (trava)
            {
                chegou = fim;
                novos = nos.Where(n => n.Ip != null && !donos.ContainsKey(n.Ip.ToString())).Select(n => n.Ip).ToList();
            }
            foreach (var ip in novos)
            {
                string d = Privado(ip) || DaCloudflare(ip) ? "" : Dono(ip);
                lock (trava) donos[ip.ToString()] = d;
            }
        }

        /// <summary>Dono do nó segundo o nome público dele (ex.: embratel.net.br), ou vazio.</summary>
        static string Dono(IPAddress ip)
        {
            try
            {
                var p = Dns.GetHostEntry(ip).HostName.ToLowerInvariant().TrimEnd('.').Split('.');
                if (p.Length < 2 || p.All(x => x.All(char.IsDigit))) return "";
                int n = p.Length > 2 && p.Last().Length == 2 && p[p.Length - 2].Length <= 3 ? 3 : 2;
                return string.Join(".", p.Skip(p.Length - n));
            }
            catch (SocketException) { return ""; }
            catch (ArgumentException) { return ""; }
        }

        static bool Na(IPAddress ip, string rede, int bits)
        {
            Func<IPAddress, uint> num = x => { var b = x.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); };
            return num(ip) >> (32 - bits) == num(IPAddress.Parse(rede)) >> (32 - bits);
        }
        static bool Privado(IPAddress ip)
        {
            return Na(ip, "10.0.0.0", 8) || Na(ip, "100.64.0.0", 10) || Na(ip, "172.16.0.0", 12) || Na(ip, "192.168.0.0", 16);
        }
        static bool DaCloudflare(IPAddress ip)
        {
            return Na(ip, "104.16.0.0", 12) || Na(ip, "172.64.0.0", 13) || Na(ip, "162.158.0.0", 15) || Na(ip, "141.101.64.0", 18)
                || Na(ip, "108.162.192.0", 18) || Na(ip, "198.41.128.0", 17) || Na(ip, "188.114.96.0", 20) || Na(ip, "190.93.240.0", 20)
                || Na(ip, "197.234.240.0", 22) || Na(ip, "173.245.48.0", 20) || Na(ip, "103.21.244.0", 22);
        }

        /// <summary>Roteador, redes do meio e Cloudflare, nesta ordem. Vazio até o primeiro teste acabar.</summary>
        public List<Trecho> Trechos(IPAddress roteador)
        {
            lock (trava)
            {
                var casa = new Trecho { Nome = new Txt("Teu roteador", "Your router") };
                var entrada = new Trecho { Nome = new Txt("Cloudflare", "Cloudflare") };
                var meio = new List<Trecho>();
                if (nos.Count == 0) return meio;
                var mudos = new List<No>();
                for (int i = 0; i < nos.Count; i++)
                {
                    var n = nos[i];
                    if (n.Ip == null) { mudos.Add(n); continue; }
                    Trecho t;
                    if (DaCloudflare(n.Ip)) t = entrada;
                    else if (meio.Count == 0 && (n.Ip.Equals(roteador) || Na(n.Ip, "192.168.0.0", 16))) t = casa;
                    else
                    {
                        var ult = meio.LastOrDefault();
                        string dono; donos.TryGetValue(n.Ip.ToString(), out dono); dono = dono ?? "";
                        bool junta = ult != null && (ult.Nos.All(x => x.Ip == null || Privado(x.Ip)) || Privado(n.Ip)
                            || ult.Nos.Any(x => x.Ip != null && Na(x.Ip, n.Ip.ToString(), 16)) || (dono != "" && dono == ult.Dono));
                        if (!junta) meio.Add(new Trecho { Nome = meio.Count == 0 ? new Txt("Teu provedor", "Your provider") : new Txt("Operadora", "Carrier") });
                        t = meio.Last();
                        if (t.Dono == "") t.Dono = dono;
                    }
                    t.Nos.AddRange(mudos); mudos.Clear();
                    t.Nos.Add(n);
                }
                while (meio.Count > 5)
                {
                    var fim = meio.Last();
                    meio.Remove(fim);
                    meio.Last().Nos.AddRange(fim.Nos);
                    if (meio.Last().Dono != fim.Dono) meio.Last().Dono = "";
                }
                var todos = new List<Trecho>();
                if (casa.Nos.Count > 0) todos.Add(casa);
                todos.AddRange(meio);
                todos.Add(entrada);
                int parou = chegou ? int.MaxValue : nos.Where(n => n.Respondeu).Select(n => n.Ttl).DefaultIfEmpty(0).Max();
                foreach (var t in todos)
                {
                    t.Ms = t.Nos.Where(n => n.Ms >= 0).Select(n => n.Ms).DefaultIfEmpty(-1).Last();
                    if (t.Nos.Count > 0 && t.Nos.Min(n => n.Ttl) > parou) t.Nivel = Nivel.Ruim;
                }
                return todos;
            }
        }
    }
}
