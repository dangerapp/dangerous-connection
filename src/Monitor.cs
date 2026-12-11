// Junta as medições, lê o registro do jogo e decide onde está o problema.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DangerousConnection
{
    enum Nivel { SemDados, Bom, Atencao, Ruim }

    class Evento
    {
        public DateTime Quando = DateTime.Now;
        public Nivel Nivel;
        public Txt Texto;
    }

    class Checagem
    {
        public Nivel Nivel;
        public Txt Valor, Estado;
    }

    class Diagnostico
    {
        public string Codigo = "medindo";
        public Nivel Nivel = Nivel.SemDados;
        public Txt Titulo = new Txt("Medindo a tua conexão…", "Measuring your connection…");
        public Txt Conselho = new Txt("Leva alguns segundos.", "This takes a few seconds.");
        public Checagem Pc = new Checagem(), Rede = new Checagem(), Provedor = new Checagem(), Servidor = new Checagem();
    }

    /// <summary>O que o próprio jogo escreveu no registro dele. Um por janela aberta do jogo.</summary>
    class Partida
    {
        public int Pid;
        public string Arquivo;
        public long Posicao;
        public double Rtt = -1;
        public bool Dentro, Fechando, Congelado;
        public DateTime? CaiuEm;
        public Txt? Motivo;     // por que o servidor recusou ou expulsou
    }

    class Monitor
    {
        public readonly Historico Servidor = new Historico(1300), Cloudflare = new Historico(3700), Roteador = new Historico(1000);
        public readonly Sonda Sonda = new Sonda();
        public readonly Caminho Caminho = new Caminho();
        public readonly DateTime Inicio = DateTime.Now;
        public volatile RedeLocal Rede = new RedeLocal();
        public volatile Diagnostico Atual = new Diagnostico();
        public volatile bool JogoAberto;
        public double CpuPc = -1, RamPc = -1, CpuJogo = -1, RamJogoGb = -1;
        public event Action<Evento> Novo;

        readonly List<Evento> eventos = new List<Evento>();
        readonly Dictionary<int, Partida> partidas = new Dictionary<int, Partida>();
        volatile IPAddress destino, ultimoDestino;

        /// <summary>Só para testes: "rede", "provedor", "servidor" ou "pc" finge um problema após 25 s.</summary>
        public static string Simular = "";
        /// <summary>Só para testes: aceita registros de qualquer processo.</summary>
        public static bool LogDeTeste;
        bool Fingir(string qual) { return Simular == qual && (DateTime.Now - Inicio).TotalSeconds > 25; }

        public List<Evento> Eventos { get { lock (eventos) return eventos.ToList(); } }
        /// <summary>Ping que o próprio jogo mede, ou -1.</summary>
        public double PingNoJogo
        {
            get { lock (partidas) return partidas.Values.Where(p => p.Dentro && p.Rtt > 0).Select(p => p.Rtt).DefaultIfEmpty(-1).Max(); }
        }
        public bool Dentro { get { lock (partidas) return partidas.Values.Any(p => p.Dentro); } }

        public void Iniciar()
        {
            Registrar(Nivel.SemDados, "Monitoramento iniciado", "Monitoring started");
            Tarefa.Repetir(3000, () =>
            {
                if (destino == null)
                    destino = Dns.GetHostAddresses(Jogo.Host).FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                double ms = destino == null || Fingir("corte") ? -1 : Sonda.Medir(destino);
                if (Fingir("servidor")) ms = ms < 0 ? ms : ms + 260;
                if (Fingir("provedor") && ms >= 0) ms += 150;
                if (ms < 0) destino = null;
                Servidor.Juntar(ms);
            });
            Tarefa.Repetir(1000, () =>
            {
                var ip = destino;
                if (ip == null && Cloudflare.Total == 0) return;
                double ms = ip == null || Fingir("corte") ? -1 : Pingar(ip);
                if (Fingir("provedor") && ms >= 0) ms += 150;
                Cloudflare.Juntar(ms);
            });
            Tarefa.Repetir(15000, () => Rede = RedeLocal.Ler());
            Tarefa.Repetir(8000, () =>
            {
                // Mesmo sem internet, testa de novo o último destino: mostra até que nó a conexão chega.
                var ip = destino;
                if (ip != null) ultimoDestino = ip; else ip = ultimoDestino;
                if (Fingir("corte")) Caminho.CorteDeTeste = 9;
                if (ip != null) Caminho.Medir(ip);
            });
            Tarefa.Repetir(1000, () =>
            {
                var r = Rede.Roteador;
                if (r != null) Roteador.Juntar(Fingir("rede") && DateTime.Now.Second % 3 == 0 ? -1 : Pingar(r));
            });
            Tarefa.Repetir(2000, LerPc);
            Tarefa.Repetir(1000, () => { LerJogo(); Avaliar(); });
        }

        static double Pingar(IPAddress ip)
        {
            try
            {
                using (var p = new Ping())
                {
                    var r = p.Send(ip, 1000);
                    return r.Status == IPStatus.Success ? r.RoundtripTime : -1;
                }
            }
            catch (PingException) { return -1; }
        }

        void Registrar(Nivel n, string pt, string en)
        {
            var e = new Evento { Nivel = n, Texto = new Txt(pt, en) };
            lock (eventos) { eventos.Add(e); if (eventos.Count > 500) eventos.RemoveAt(0); }
            var f = Novo;
            if (f != null) f(e);
        }

        // ---------- PC ----------
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long parado, out long kernel, out long usuario);
        [StructLayout(LayoutKind.Sequential)]
        struct Memoria { public uint Tam, Uso; public ulong a, b, c, d, e, f, g; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memoria m);
        long antesParado, antesTotal;
        double antesCpuJogo; DateTime antesQuando; int antesQtd;
        readonly Queue<double> cpus = new Queue<double>();

        void LerPc()
        {
            long parado, kernel, usuario;
            if (GetSystemTimes(out parado, out kernel, out usuario))
            {
                long total = kernel + usuario;
                if (antesTotal > 0 && total > antesTotal)
                {
                    cpus.Enqueue(Fingir("pc") ? 97 : 100.0 * (1 - (double)(parado - antesParado) / (total - antesTotal)));
                    if (cpus.Count > 5) cpus.Dequeue();
                    CpuPc = cpus.Average();
                }
                antesParado = parado; antesTotal = total;
            }
            var m = new Memoria { Tam = (uint)Marshal.SizeOf(typeof(Memoria)) };
            if (GlobalMemoryStatusEx(ref m)) RamPc = m.Uso;

            double cpu = 0, ram = 0; int qtd = 0;
            foreach (var p in Process.GetProcessesByName(Jogo.Processo))
                using (p)
                    try { cpu += p.TotalProcessorTime.TotalMilliseconds; ram += p.WorkingSet64; qtd++; }
                    catch (Win32Exception) { } catch (InvalidOperationException) { }
            var agora = DateTime.UtcNow;
            CpuJogo = qtd > 0 && qtd == antesQtd
                ? Math.Max(0, 100 * (cpu - antesCpuJogo) / (agora - antesQuando).TotalMilliseconds / Environment.ProcessorCount) : -1;
            RamJogoGb = qtd > 0 ? ram / (1 << 30) : -1;
            antesCpuJogo = cpu; antesQuando = agora; antesQtd = qtd;
        }

        // ---------- registro do jogo (somente leitura) ----------
        static bool Vivo(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) return !p.HasExited && (LogDeTeste || p.ProcessName == Jogo.Processo); }
            catch (ArgumentException) { return false; }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        void LerJogo()
        {
            var achados = new Dictionary<int, string>();
            if (Directory.Exists(Jogo.PastaDeLogs))
                foreach (string f in Directory.GetFiles(Jogo.PastaDeLogs, "game-*.log").OrderBy(x => x))
                {
                    var m = Regex.Match(f, @"-(\d+)\.log$");
                    int pid;
                    if (m.Success && int.TryParse(m.Groups[1].Value, out pid)) achados[pid] = f; // fica o mais novo
                }
            lock (partidas)
            {
                foreach (var a in achados)
                {
                    if (partidas.ContainsKey(a.Key) || !Vivo(a.Key)) continue;
                    var nova = new Partida { Pid = a.Key, Arquivo = a.Value };
                    bool jaRodava = (DateTime.Now - File.GetCreationTime(a.Value)).TotalSeconds > 15;
                    Ler(nova, jaRodava);
                    partidas[a.Key] = nova;
                    if (!jaRodava) Registrar(Nivel.SemDados, "Pirates Empire aberto", "Pirates Empire opened");
                }
                foreach (var p in partidas.Values.ToList())
                {
                    bool vivo = Vivo(p.Pid);
                    Ler(p, false);
                    if (vivo)
                    {
                        // Ao fechar o jogo ele também se desconecta; espera um pouco para não dar alarme falso.
                        if (p.CaiuEm != null && !p.Fechando && (DateTime.Now - p.CaiuEm.Value).TotalSeconds > 4)
                        {
                            p.CaiuEm = null;
                            if (p.Motivo == null) Registrar(Nivel.Ruim, "O jogo caiu do servidor", "The game lost its server connection");
                        }
                        continue;
                    }
                    if (p.Fechando) Registrar(Nivel.SemDados, "Pirates Empire fechado", "Pirates Empire closed");
                    else Registrar(Nivel.Atencao, "O jogo fechou de repente", "The game closed unexpectedly");
                    partidas.Remove(p.Pid);
                }
                JogoAberto = partidas.Count > 0;
            }
        }

        void Ler(Partida p, bool silencioso)
        {
            try
            {
                using (var s = new FileStream(p.Arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (silencioso) p.Posicao = Math.Max(0, s.Length - 262144);
                    if (s.Length <= p.Posicao) return;
                    s.Position = p.Posicao;
                    var buf = new byte[(int)Math.Min(s.Length - p.Posicao, 1 << 20)];
                    int n = s.Read(buf, 0, buf.Length);
                    int fim = Array.LastIndexOf(buf, (byte)'\n', Math.Max(0, n - 1));
                    if (n == 0 || fim < 0) return;
                    p.Posicao += fim + 1;
                    foreach (string l in Encoding.UTF8.GetString(buf, 0, fim).Split('\n')) Linha(p, l, silencioso);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Linha(Partida p, string l, bool silencioso)
        {
            Action<Nivel, string, string> avisar = (n, pt, en) => { if (!silencioso) Registrar(n, pt, en); };
            Match m;
            if ((m = Regex.Match(l, @"\[Net\] rtt (\d+) .*auth (True|False)")).Success)
            {
                p.Dentro = m.Groups[2].Value == "True";
                if (p.Dentro) { p.Rtt = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); p.Motivo = null; }
            }
            else if (l.Contains("[GameServer] Auth OK"))
            {
                p.Dentro = true; p.CaiuEm = null; p.Motivo = null;
                avisar(Nivel.Bom, "Jogo conectado ao servidor", "Game connected to the server");
            }
            else if (l.Contains("[GameServer] Disconnected")) { p.Dentro = false; p.CaiuEm = DateTime.Now; }
            else if (l.Contains("[GameServer] Reconnecting"))
                avisar(Nivel.Atencao, "O jogo está tentando reconectar", "The game is trying to reconnect");
            else if ((m = Regex.Match(l, @"\[GameServer\] Kicked: (.+)")).Success)
            {
                string t = m.Groups[1].Value.Trim();
                p.Motivo = t.StartsWith("Logged in from another")
                    ? new Txt("A conta foi aberta em outro lugar", "The account was opened somewhere else")
                    : new Txt("O servidor te desconectou: " + t, "The server kicked you: " + t);
                avisar(Nivel.Ruim, p.Motivo.Value.Pt, p.Motivo.Value.En);
            }
            else if ((m = Regex.Match(l, @"\[GameServer\] Auth failed: (.+)")).Success)
            {
                string t = m.Groups[1].Value.Trim();
                p.Motivo = t.Contains("VPN")
                    ? new Txt("O jogo recusou a conexão: VPN ou redutor de ping ligado", "The game refused the connection: VPN or ping reducer on")
                    : new Txt("O jogo recusou a entrada: " + t, "The game refused the login: " + t);
                p.Dentro = false;
                avisar(Nivel.Ruim, p.Motivo.Value.Pt, p.Motivo.Value.En);
            }
            else if ((m = Regex.Match(l, @"\[Stall\] .*frame for ([\d.]+) s; last step: (\w+)")).Success)
            {
                if (m.Groups[2].Value == "start") return; // carregamento normal ao abrir
                p.Congelado = true;
                avisar(Nivel.Atencao, "O jogo congelou por mais de " + m.Groups[1].Value + " s (PC, não internet)",
                    "The game froze for over " + m.Groups[1].Value + " s (PC, not internet)");
            }
            else if (l.Contains("[Stall] over")) p.Congelado = false;
            else if (l.Contains("[Quit]")) { p.Fechando = true; p.CaiuEm = null; p.Dentro = false; }
        }

        // ---------- diagnóstico ----------
        string candidato = "medindo"; int vezes; DateTime desde = DateTime.Now;

        static Txt Ms(double v) { string s = v < 0 ? "—" : v.ToString("0") + " ms"; return new Txt(s, s); }

        void Avaliar()
        {
            var d = new Diagnostico();
            var rot = Roteador.Resumir(15);
            var cf = Cloudflare.Resumir(15);
            var srv = Servidor.Resumir(14);
            // Compara com a base, não com a média: senão um problema longo viraria o "normal".
            double cfNormal = Cloudflare.Resumir(3600).Base, srvNormal = Servidor.Resumir(3600).Base;

            bool roteadorMudo = Roteador.Total > 5 && Roteador.Boas == 0; // muitos roteadores ignoram ping
            d.Rede.Valor = rot.Mediana == 0 ? new Txt("< 1 ms", "< 1 ms") : Ms(rot.Mediana);
            d.Rede.Nivel = rot.Total < 4 || roteadorMudo ? Nivel.SemDados : rot.Falhas >= 20 ? Nivel.Ruim
                : rot.Falhas >= 10 || rot.Mediana > 30 ? Nivel.Atencao : Nivel.Bom;
            d.Provedor.Valor = Ms(cf.Mediana);
            d.Provedor.Nivel = cf.Total < 4 ? Nivel.SemDados : cf.Falhas >= 20 ? Nivel.Ruim
                : cf.Falhas >= 10 || cf.Mediana > cfNormal + 40 ? Nivel.Atencao : Nivel.Bom;
            d.Servidor.Valor = Ms(srv.Mediana);
            d.Servidor.Nivel = srv.Total < 3 ? Nivel.SemDados : srv.Falhas >= 50 ? Nivel.Ruim
                : srv.Falhas > 0 || srv.Mediana > srvNormal + 80 ? Nivel.Atencao : Nivel.Bom;
            bool congelado; Txt? motivo; bool caiu;
            lock (partidas)
            {
                congelado = partidas.Values.Any(p => p.Congelado);
                motivo = partidas.Values.Select(p => p.Motivo).FirstOrDefault(x => x != null);
                caiu = partidas.Values.Any(p => !p.Dentro && !p.Fechando && p.Rtt > 0 && p.CaiuEm == null);
            }
            string cpu = CpuPc < 0 ? "—" : "CPU " + CpuPc.ToString("0") + "%";
            d.Pc.Valor = new Txt(cpu, cpu);
            d.Pc.Nivel = CpuPc < 0 ? Nivel.SemDados : congelado ? Nivel.Ruim : CpuPc > 90 || RamPc > 92 ? Nivel.Atencao : Nivel.Bom;

            foreach (var c in new[] { d.Pc, d.Rede, d.Provedor, d.Servidor })
                c.Estado = c.Nivel == Nivel.Bom ? new Txt("Normal", "Normal") : c.Nivel == Nivel.Atencao ? new Txt("Atenção", "Warning")
                    : c.Nivel == Nivel.Ruim ? new Txt("Problema", "Problem") : new Txt("Medindo…", "Measuring…");
            if (roteadorMudo) d.Rede.Estado = new Txt("Sem dados", "No data");
            if (d.Pc.Nivel == Nivel.Atencao && CpuPc <= 90)
            {
                string ram = "RAM " + RamPc.ToString("0") + "%";
                d.Pc.Valor = new Txt(ram, ram);
            }

            Decidir(d, cf, motivo, congelado, caiu);

            // Só troca o diagnóstico quando ele se repete, para não piscar.
            if (d.Codigo == candidato) vezes++; else { candidato = d.Codigo; vezes = 1; }
            var antes = Atual;
            if (d.Codigo != antes.Codigo && vezes < 3 && antes.Codigo != "medindo")
            {
                d.Codigo = antes.Codigo; d.Nivel = antes.Nivel; d.Titulo = antes.Titulo; d.Conselho = antes.Conselho;
            }
            if (d.Codigo != antes.Codigo)
            {
                bool eraProblema = antes.Nivel == Nivel.Atencao || antes.Nivel == Nivel.Ruim;
                // Quedas e expulsões já foram registradas com o motivo do próprio jogo.
                if (d.Codigo != "recusado" && d.Codigo != "caiu" && d.Codigo != "congelou" && (d.Nivel == Nivel.Atencao || d.Nivel == Nivel.Ruim))
                    Registrar(d.Nivel, d.Titulo.Pt, d.Titulo.En);
                else if (eraProblema && d.Nivel == Nivel.Bom)
                {
                    int s = Math.Max(1, (int)(DateTime.Now - desde).TotalSeconds);
                    string t = s < 90 ? s + " s" : s / 60 + " min";
                    Registrar(Nivel.Bom, "Voltou ao normal (durou " + t + ")", "Back to normal (lasted " + t + ")");
                }
                desde = DateTime.Now;
            }
            Atual = d;
        }

        static bool HoraDoReinicio()
        {
            try
            {
                var h = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "W. Europe Standard Time");
                return h.Hour == 8 && h.Minute < 15;
            }
            catch (TimeZoneNotFoundException) { return false; }
        }

        void Decidir(Diagnostico d, Resumo cf, Txt? motivo, bool congelado, bool caiu)
        {
            if (d.Servidor.Nivel == Nivel.SemDados && d.Provedor.Nivel == Nivel.SemDados) return;
            if (motivo != null)
                Por(d, "recusado", Nivel.Ruim, motivo.Value, new Txt(
                    "Feche e abra o jogo. Se usa VPN ou redutor de ping, desligue antes.",
                    "Close and reopen the game. If you use a VPN or ping reducer, turn it off first."));
            else if (d.Rede.Nivel >= Nivel.Atencao)
                Por(d, "rede", d.Rede.Nivel, new Txt("Problema na tua rede de casa", "Problem in your home network"), Rede.WiFi
                    ? new Txt("O roteador está falhando para responder. Use cabo de rede ou chegue mais perto do roteador.",
                              "Your router is failing to reply. Use a network cable or move closer to the router.")
                    : new Txt("O roteador está falhando para responder. Confira o cabo e reinicie o roteador.",
                              "Your router is failing to reply. Check the cable and restart the router."));
            else if (cf.Total >= 4 && cf.Boas == 0)
                Por(d, "internet", Nivel.Ruim, new Txt("Sem internet", "No internet"), new Txt(
                    "A conexão não chega ao jogo. Veja no caminho abaixo até onde ela vai, reinicie o roteador ou fale com o provedor.",
                    "The connection does not reach the game. See in the path below how far it gets, restart the router or contact your provider."));
            else if (d.Provedor.Nivel >= Nivel.Atencao)
                Por(d, "provedor", d.Provedor.Nivel, new Txt("Problema no teu provedor de internet", "Problem at your internet provider"), new Txt(
                    "A tua casa está bem, mas a conexão piora logo depois. Se continuar, mande o relatório para o provedor.",
                    "Your home is fine, but the connection gets worse right after it. If it lasts, send the report to your provider."));
            else if (d.Servidor.Nivel >= Nivel.Atencao && HoraDoReinicio())
                Por(d, "reinicio", Nivel.Atencao, new Txt("Reinício diário do servidor", "Daily server restart"), new Txt(
                    "O jogo reinicia todo dia às 08:00 no horário europeu. Espere alguns minutos.",
                    "The game restarts every day at 08:00 European time. Wait a few minutes."));
            else if (d.Servidor.Nivel >= Nivel.Atencao)
                Por(d, "servidor", d.Servidor.Nivel, new Txt("Servidor do jogo instável", "Game server unstable"), new Txt(
                    "O problema está no servidor do jogo ou no caminho até ele. A tua internet está normal.",
                    "The problem is the game server or the path to it. Your internet is fine."));
            else if (caiu)
                Por(d, "caiu", Nivel.Ruim, new Txt("O jogo caiu do servidor", "The game lost its server connection"), new Txt(
                    "A tua internet está normal agora. Feche e abra o jogo para entrar de novo.",
                    "Your internet is fine now. Close and reopen the game to get back in."));
            else if (congelado)
                Por(d, "congelou", Nivel.Atencao, new Txt("O jogo congelou", "The game froze"), new Txt(
                    "O travamento é do PC, não da internet.", "This freeze comes from the PC, not the internet."));
            else if (d.Pc.Nivel >= Nivel.Atencao)
                Por(d, "pc", Nivel.Atencao, new Txt("Teu PC está sobrecarregado", "Your PC is overloaded"), new Txt(
                    "A internet está normal. Feche programas pesados para o jogo não travar.",
                    "Your internet is fine. Close heavy programs so the game does not stutter."));
            else
                Por(d, "ok", Nivel.Bom, new Txt("Tudo certo", "All good"), JogoAberto
                    ? new Txt("Tua conexão com o Pirates Empire está estável. O ping que sobra é a distância até o servidor, na Europa.",
                              "Your connection to Pirates Empire is steady. The remaining ping is the distance to the server in Europe.")
                    : new Txt("Conexão estável. Abra o Pirates Empire para acompanhar também o que acontece dentro do jogo.",
                              "Steady connection. Open Pirates Empire to also track what happens inside the game."));
        }

        static void Por(Diagnostico d, string codigo, Nivel n, Txt titulo, Txt conselho)
        {
            d.Codigo = codigo; d.Nivel = n; d.Titulo = titulo; d.Conselho = conselho;
        }

        /// <summary>Relatório para mandar a alguém. Não inclui nome, IP nem conta.</summary>
        public string Relatorio()
        {
            var s = new StringBuilder();
            Func<double, string> f = v => v < 0 ? "—" : v.ToString("0") + " ms";
            s.AppendLine("Dangerous Connection - " + L.T("relatório de conexão", "connection report"));
            s.AppendLine(L.T("De ", "From ") + Inicio.ToString("yyyy-MM-dd HH:mm") + L.T(" até ", " to ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            s.AppendLine();
            s.AppendLine(L.T("Diagnóstico agora: ", "Diagnosis now: ") + Atual.Titulo);
            s.AppendLine(L.T("Tipo de conexão: ", "Connection type: ") + (!Rede.Achou ? "—" : Rede.WiFi ? "Wi-Fi" : L.T("cabo", "cable")));
            s.AppendLine();
            foreach (var x in new[] {
                new { N = L.T("Roteador", "Router"), H = Roteador },
                new { N = "Cloudflare (" + Cidades.Nome(Sonda.Entrada) + ")", H = Cloudflare },
                new { N = L.T("Servidor do jogo", "Game server"), H = Servidor } })
                s.AppendLine(string.Format(L.T("{0}: média {1}, menor {2}, maior {3}, {4:0.0}% sem resposta ({5} medições)",
                    "{0}: average {1}, lowest {2}, highest {3}, {4:0.0}% unanswered ({5} samples)"),
                    x.N, f(x.H.Media), f(x.H.Menor), f(x.H.Maior), x.H.Falhas, x.H.Total));
            s.AppendLine(L.T("Ping medido pelo jogo: ", "Ping measured by the game: ") + f(PingNoJogo));
            s.AppendLine();
            s.AppendLine(L.T("Caminho até o jogo:", "Path to the game:"));
            foreach (var t in Caminho.Trechos(Rede.Roteador))
                s.AppendLine("  " + t.Nome + (t.Dono == "" ? "" : " (" + t.Dono + ")") + ": " + f(t.Ms) + ", " + t.Nos.Count + L.T(" nós", " hops"));
            s.AppendLine("  " + L.T("Servidor do jogo", "Game server") + ": " + f(Servidor.Resumir(60).Mediana));
            s.AppendLine();
            s.AppendLine(L.T("Acontecimentos:", "Events:"));
            foreach (var e in Eventos) s.AppendLine(e.Quando.ToString("HH:mm:ss") + "  " + e.Texto);
            return s.ToString();
        }
    }
}
