using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("Dangerous Connection")]
[assembly: AssemblyProduct("Dangerous Connection")]
[assembly: AssemblyDescription("Ping monitor for Pirates Empire")]
[assembly: AssemblyVersion("1.2.0.0")]

namespace DangerousConnection
{
    static class Programa
    {
        public const string Nome = "Dangerous Connection";
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] a)
        {
            for (int i = 0; i + 1 < a.Length; i++)
            {
                if (a[i] == "--rato") Tela.RatoDeTeste = new Point(int.Parse(a[i + 1].Split(',')[0]), int.Parse(a[i + 1].Split(',')[1]));
                if (a[i] == "--altura") Tela.AlturaDeTeste = int.Parse(a[i + 1]);
                if (a[i] == "--simular") Monitor.Simular = a[i + 1];
                if (a[i] == "--logs") { Jogo.PastaDeLogs = a[i + 1]; Monitor.LogDeTeste = true; }
            }
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Tela(a.Contains("--mini")));
        }
    }

    static class Cor
    {
        public static readonly Color Fundo = Color.FromArgb(17, 10, 31), Painel = Color.FromArgb(31, 20, 53),
            Caixa = Color.FromArgb(44, 30, 73), Borda = Color.FromArgb(70, 50, 108), Texto = Color.FromArgb(247, 242, 255),
            Fraco = Color.FromArgb(181, 168, 207), Ouro = Color.FromArgb(240, 200, 96), OuroEscuro = Color.FromArgb(196, 146, 48),
            Lilas = Color.FromArgb(170, 132, 255), Verde = Color.FromArgb(98, 224, 158), Laranja = Color.FromArgb(255, 152, 84),
            Vermelho = Color.FromArgb(255, 104, 124);

        public static Color De(Nivel n)
        {
            return n == Nivel.Bom ? Verde : n == Nivel.Atencao ? Laranja : n == Nivel.Ruim ? Vermelho : Fraco;
        }
    }

    static class Formas
    {
        public static GraphicsPath Redondo(RectangleF r, float raio)
        {
            float d = Math.Min(raio * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static string Ms(double v) { return v < 0 ? "—" : v.ToString("0") + " ms"; }
    }

    class Botao : Button
    {
        public float K = 1;
        bool dentro;
        public Botao()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { dentro = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { dentro = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Cor.Fundo);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Formas.Redondo(new RectangleF(1, 1, Width - 3, Height - 3), 9 * K))
            using (var b = new SolidBrush(dentro ? Cor.Borda : Cor.Painel))
            using (var l = new Pen(Focused && ShowFocusCues ? Cor.Texto : dentro ? Cor.Ouro : Cor.Borda, 1.3f * K))
            {
                g.FillPath(b, p);
                g.DrawPath(l, p);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Cor.Texto,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Janelinha que fica por cima do jogo. Arraste para mover; duplo clique volta.</summary>
    class Mini : Form
    {
        readonly Monitor mon;
        readonly float k;
        readonly Font fNum, fTxt;
        Point pego;

        public Mini(Monitor m, float escala)
        {
            mon = m; k = escala;
            fNum = new Font("Segoe UI Semibold", 20); fTxt = new Font("Segoe UI", 9);
            Text = Programa.Nome;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; TopMost = true; DoubleBuffered = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size((int)(258 * k), (int)(66 * k));
            var t = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(t.Right - Width - (int)(16 * k), t.Top + (int)(16 * k));
            BackColor = Cor.Fundo;
            using (var p = Formas.Redondo(new RectangleF(0, 0, Width, Height), 14 * k)) Region = new Region(p);
            MouseDown += (o, e) => pego = e.Location;
            MouseMove += (o, e) => { if (e.Button == MouseButtons.Left) Location = new Point(Left + e.X - pego.X, Top + e.Y - pego.Y); };
            MouseDoubleClick += (o, e) => Close();
        }
        // Não rouba o foco do jogo ao aparecer.
        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var d = mon.Atual;
            using (var p = Formas.Redondo(new RectangleF(1, 1, Width - 3, Height - 3), 13 * k))
            using (var b = new LinearGradientBrush(ClientRectangle, Cor.Caixa, Cor.Fundo, 20f))
            using (var l = new Pen(Cor.OuroEscuro, 1.5f * k)) { g.FillPath(b, p); g.DrawPath(l, p); }
            double v = mon.Servidor.Resumir(14).Mediana;
            string num = v < 0 ? "—" : v.ToString("0");
            using (var b = new SolidBrush(Cor.Ouro)) g.DrawString(num, fNum, b, 12 * k, 12 * k);
            float x = 12 * k + g.MeasureString(num, fNum).Width;
            using (var b = new SolidBrush(Cor.Fraco)) g.DrawString("ms", fTxt, b, x - 6 * k, 29 * k);
            using (var b = new SolidBrush(Cor.De(d.Nivel))) g.FillEllipse(b, x + 24 * k, 28 * k, 9 * k, 9 * k);
            using (var b = new SolidBrush(Cor.Texto))
            using (var f = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                g.DrawString(d.Titulo.ToString(), fTxt, b, new RectangleF(x + 37 * k, 4 * k, Width - x - 44 * k, Height - 8 * k), f);
        }
    }

    class Tela : Form
    {
        readonly Monitor mon = new Monitor();
        readonly Botao btMini, btRelatorio, btAvisos, btIdioma;
        readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
        readonly NotifyIcon bandeja = new NotifyIcon();
        readonly Font fTitulo, fGigante, fDiag, fValor, fSecao, fNormal, fForte, fMini;
        static readonly StringFormat Tipo = StringFormat.GenericTypographic;
        readonly Image logo;
        readonly float k;
        Mini mini;
        bool avisos = true;
        DateTime ultimoAviso = DateTime.MinValue;
        Point? rato = RatoDeTeste;
        public static Point? RatoDeTeste;
        const double Janela = 300, Altura = 864;
        public static int AlturaDeTeste; // só para testes: finge uma tela mais baixa

        static string ArquivoConfig { get { return Path.Combine(Application.StartupPath, "config.txt"); } }
        float F(double v) { return (float)(v * k); }
        RectangleF R(double x, double y, double w, double h) { return new RectangleF(F(x), F(y), F(w), F(h)); }

        public Tela(bool abrirMini)
        {
            float dpi;
            using (var g = CreateGraphics()) dpi = g.DpiX / 96f;
            // Em telas pequenas a janela inteira encolhe para caber.
            k = Math.Min(dpi, (float)(((AlturaDeTeste > 0 ? AlturaDeTeste : Screen.PrimaryScreen.WorkingArea.Height) - 40 * dpi) / Altura));
            Func<string, double, Font> fonte = (nome, pt) => new Font(nome, F(pt * 96 / 72), GraphicsUnit.Pixel);
            const string forte = "Segoe UI Semibold", leve = "Segoe UI";
            fTitulo = fonte(forte, 18); fGigante = fonte(forte, 38); fDiag = fonte(forte, 18); fValor = fonte(forte, 13);
            fSecao = fonte(forte, 11); fNormal = fonte(leve, 10); fForte = fonte(forte, 10); fMini = fonte(leve, 9);
            logo = Image.FromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"));
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Text = Programa.Nome;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size((int)F(1000), (int)F(Altura));
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Cor.Fundo;
            DoubleBuffered = true;

            Carregar();
            btMini = Novo(496, 112, (o, e) => AbrirMini());
            btRelatorio = Novo(616, 112, (o, e) => SalvarRelatorio());
            btAvisos = Novo(736, 132, (o, e) => { avisos = !avisos; Salvar(); Atualizar(); });
            btIdioma = Novo(876, 104, (o, e) => { L.Ingles = !L.Ingles; Salvar(); Atualizar(); });

            bandeja.Icon = Icon;
            bandeja.Text = Programa.Nome;
            bandeja.Visible = true;
            bandeja.DoubleClick += (o, e) => Voltar();
            mon.Novo += AoAcontecer;
            mon.Iniciar();

            MouseMove += (o, e) => { rato = e.Location; Invalidate(); };
            MouseLeave += (o, e) => { rato = null; Invalidate(); };
            relogio.Interval = 500;
            relogio.Tick += (o, e) => Atualizar();
            relogio.Start();
            Atualizar();
            FormClosed += (o, e) => bandeja.Dispose();
            if (abrirMini) Shown += (o, e) => AbrirMini();
        }

        Botao Novo(double x, double w, EventHandler clique)
        {
            var b = new Botao { Bounds = Rectangle.Round(R(x, 24, w, 34)), Font = fMini, K = k };
            b.Click += clique;
            Controls.Add(b);
            return b;
        }

        void Carregar()
        {
            try
            {
                if (!File.Exists(ArquivoConfig)) return;
                foreach (string l in File.ReadAllLines(ArquivoConfig))
                {
                    if (l.StartsWith("lang=")) L.Ingles = l.Substring(5).Trim() == "en";
                    if (l.StartsWith("alerts=")) avisos = l.Substring(7).Trim() != "off";
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        void Salvar()
        {
            try { File.WriteAllLines(ArquivoConfig, new[] { "lang=" + (L.Ingles ? "en" : "pt"), "alerts=" + (avisos ? "on" : "off") }); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        float EscalaDaTela() { using (var g = CreateGraphics()) return g.DpiX / 96f; }

        void AbrirMini()
        {
            if (mini != null) return;
            mini = new Mini(mon, EscalaDaTela());
            mini.FormClosed += (o, e) => { mini = null; Voltar(); };
            mini.Show();
            Hide();
        }

        void Voltar()
        {
            if (mini != null) { mini.Close(); return; }
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        void SalvarRelatorio()
        {
            using (var d = new SaveFileDialog { FileName = "dangerous-connection-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt", Filter = "Texto|*.txt" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(d.FileName, mon.Relatorio(), Encoding.UTF8); }
                catch (Exception e)
                {
                    if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                    MessageBox.Show(this, L.T("Não consegui salvar nesse lugar. Escolha outra pasta.", "Could not save there. Pick another folder."), Programa.Nome);
                }
            }
        }

        void AoAcontecer(Evento ev)
        {
            if (!avisos || ev.Nivel < Nivel.Atencao || !IsHandleCreated) return;
            if ((DateTime.Now - ultimoAviso).TotalSeconds < 30) return;
            ultimoAviso = DateTime.Now;
            try { BeginInvoke((Action)(() => bandeja.ShowBalloonTip(5000, Programa.Nome, ev.Texto.ToString(), ToolTipIcon.Warning))); }
            catch (InvalidOperationException) { } // janela fechando
        }

        void Atualizar()
        {
            btMini.Text = L.T("Modo mini", "Mini mode");
            btRelatorio.Text = L.T("Salvar relatório", "Save report");
            btAvisos.Text = avisos ? L.T("Avisos: ligados", "Alerts: on") : L.T("Avisos: desligados", "Alerts: off");
            btIdioma.Text = L.T("English", "Português");
            if (mini != null) mini.Invalidate(); else Invalidate();
        }

        // ---------- desenho ----------
        void Escrever(Graphics g, string s, Font f, Color c, double x, double y)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, F(x), F(y), Tipo);
        }
        float Largura(Graphics g, string s, Font f) { return g.MeasureString(s, f, 9999, Tipo).Width / k; }
        void Meio(Graphics g, string s, Font f, Color c, double x, double y) { Escrever(g, s, f, c, x - Largura(g, s, f) / 2, y); }
        void Direita(Graphics g, string s, Font f, Color c, double x, double y) { Escrever(g, s, f, c, x - Largura(g, s, f), y); }
        void Ponto(Graphics g, Color c, double x, double y, double d)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, R(x, y, d, d));
        }
        void Cartao(Graphics g, double x, double y, double w, double h)
        {
            var r = R(x, y, w, h);
            using (var p = Formas.Redondo(r, F(16)))
            using (var b = new LinearGradientBrush(r, Color.FromArgb(38, 25, 65), Cor.Painel, 90f))
            using (var l = new Pen(Cor.Borda, k)) { g.FillPath(b, p); g.DrawPath(l, p); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Cabecalho(g);
            Medidor(g);
            Diagnostico(g);
            Grafico(g);
            Detalhes(g);
            Acontecimentos(g);
            DesenharCaminho(g); // por último: o balão dos nós fica por cima
        }

        void Cabecalho(Graphics g)
        {
            g.DrawImage(logo, R(12, 6, 143, 68));
            using (var b = new LinearGradientBrush(R(160, 10, 300, 40), Color.FromArgb(255, 226, 140), Cor.Ouro, 90f))
                g.DrawString(Programa.Nome, fTitulo, b, F(164), F(11), Tipo);
            bool dentro = mon.Dentro;
            Ponto(g, dentro ? Cor.Verde : mon.JogoAberto ? Cor.Laranja : Cor.Fraco, 165, 52, 8);
            Escrever(g, dentro ? L.T("Monitorando o Pirates Empire", "Monitoring Pirates Empire")
                : mon.JogoAberto ? L.T("Pirates Empire aberto, fora do servidor", "Pirates Empire open, not in the server")
                : L.T("Esperando o Pirates Empire abrir", "Waiting for Pirates Empire to open"), fNormal, Cor.Fraco, 179, 46);
            using (var b = new LinearGradientBrush(R(20, 78, 960, 2), Cor.Ouro, Cor.Fundo, 0f)) g.FillRectangle(b, R(20, 78, 960, 1.5));
        }

        void Medidor(Graphics g)
        {
            Cartao(g, 20, 92, 300, 222);
            double v = mon.Servidor.Resumir(14).Mediana, normal = mon.Servidor.Resumir(3600).Base;
            var arco = R(82, 110, 176, 176);
            using (var p = new Pen(Cor.Caixa, F(13)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, arco, 140, 260);
            if (v >= 0)
                using (var b = new LinearGradientBrush(R(70, 110, 200, 176), Cor.Lilas, Cor.Ouro, 0f))
                using (var p = new Pen(b, F(13)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, arco, 140, (float)Math.Max(3, 260 * Math.Min(1, v / 400)));
            Meio(g, "PING", fMini, Cor.Fraco, 170, 142);
            Meio(g, v < 0 ? "—" : v.ToString("0"), fGigante, Cor.Texto, 170, 154);
            Meio(g, "ms", fSecao, Cor.Ouro, 170, 216);
            string nota = v < 0 ? "" : v < 100 ? L.T("Ótimo", "Great") : v < 150 ? L.T("Bom", "Good") : v < 200 ? L.T("Médio", "Fair") : L.T("Alto", "High");
            Meio(g, nota, fForte, v < 150 ? Cor.Verde : v < 200 ? Cor.Ouro : Cor.Laranja, 170, 246);
            Meio(g, L.T("Normal para ti: ", "Normal for you: ") + Formas.Ms(normal), fMini, Cor.Fraco, 170, 286);
        }

        void Diagnostico(Graphics g)
        {
            var d = mon.Atual;
            Color c = Cor.De(d.Nivel);
            Cartao(g, 336, 92, 644, 222);
            using (var b = new SolidBrush(Color.FromArgb(45, c))) g.FillEllipse(b, R(358, 110, 34, 34));
            Ponto(g, c, 368, 120, 14);
            Escrever(g, d.Titulo.ToString(), fDiag, Cor.Texto, 404, 109);
            using (var b = new SolidBrush(Cor.Fraco)) g.DrawString(d.Conselho.ToString(), fNormal, b, R(355, 152, 606, 44));

            string[] nomes = { L.T("Teu PC", "Your PC"), L.T("Tua rede", "Your network"), L.T("Teu provedor", "Your provider"), L.T("Servidor do jogo", "Game server") };
            var itens = new[] { d.Pc, d.Rede, d.Provedor, d.Servidor };
            for (int i = 0; i < 4; i++)
            {
                double x = 356 + i * 153;
                if (i > 0)
                    using (var p = new Pen(Cor.De(itens[i].Nivel), F(2))) g.DrawLine(p, F(x - 10), F(252), F(x), F(252));
                using (var p = Formas.Redondo(R(x, 206, 143, 92), F(12)))
                using (var b = new SolidBrush(Cor.Caixa)) g.FillPath(b, p);
                Escrever(g, nomes[i], fMini, Cor.Fraco, x + 14, 216);
                Escrever(g, itens[i].Valor.ToString() ?? "—", fValor, Cor.Texto, x + 14, 236);
                Color ci = Cor.De(itens[i].Nivel);
                Ponto(g, ci, x + 14, 274, 8);
                Escrever(g, itens[i].Estado.ToString() ?? "", fMini, ci, x + 28, 269);
            }
        }

        /// <summary>Teu PC &gt;&gt;&gt; roteador &gt;&gt;&gt; provedor &gt;&gt;&gt; … &gt;&gt;&gt; servidor do jogo.</summary>
        void DesenharCaminho(Graphics g)
        {
            Cartao(g, 20, 328, 960, 132);
            Escrever(g, L.T("Caminho até o jogo", "Path to the game"), fSecao, Cor.Texto, 38, 340);
            var d = mon.Atual;
            var meio = mon.Caminho.Trechos(mon.Rede.Roteador);
            if (meio.Count == 0)
            {
                Escrever(g, L.T("Descobrindo por onde a tua conexão passa…", "Finding out where your connection goes…"), fNormal, Cor.Fraco, 38, 390);
                return;
            }
            double cf = mon.Cloudflare.Resumir(60).Mediana, srv = mon.Servidor.Resumir(14).Mediana;
            double salto = cf >= 0 && srv > cf ? srv - cf : -1;

            var nos = new List<Trecho> { new Trecho { Nome = new Txt("Teu PC", "Your PC"), Nivel = d.Pc.Nivel } };
            nos.AddRange(meio);
            var entrada = nos.Last();
            entrada.Ms = cf;
            entrada.Dono = string.IsNullOrEmpty(mon.Sonda.Entrada) ? "" : Cidades.Nome(mon.Sonda.Entrada);
            if (entrada.Nivel != Nivel.Ruim) entrada.Nivel = d.Provedor.Nivel;
            if (nos[1].Nome.Pt == "Teu roteador" && nos[1].Nivel != Nivel.Ruim && d.Rede.Nivel != Nivel.SemDados) nos[1].Nivel = d.Rede.Nivel;
            nos.Add(new Trecho { Nome = new Txt("Servidor do jogo", "Game server"), Dono = L.T("Europa", "Europe"), Ms = srv, Nivel = d.Servidor.Nivel });

            if (salto >= 0)
                Direita(g, L.T("A maior demora é da Cloudflare até o servidor: ", "Most of the delay is from Cloudflare to the server: ")
                    + (100 * salto / srv).ToString("0") + L.T("% do teu ping", "% of your ping"), fMini, salto / srv > 0.5 ? Cor.Ouro : Cor.Fundo, 962, 342);

            // O último trecho é mais comprido: atravessa o oceano.
            double passo = 838.0 / (nos.Count - 1 + 0.8), x = 75, yc = 385;
            int fase = Environment.TickCount / 500 & 3;
            Trecho sob = null; double xSob = 0;
            for (int i = 0; i < nos.Count; i++)
            {
                var n = nos[i];
                Color c = Cor.De(n.Nivel);
                bool ultimo = i == nos.Count - 2;
                if (i < nos.Count - 1)
                {
                    double larg = passo * (ultimo ? 1.8 : 1), a = x + 19, b = x + larg - 19;
                    var prox = nos[i + 1].Nivel;
                    Color cl = prox >= Nivel.Atencao ? Cor.De(prox) : Cor.Ouro;
                    int setas = Math.Max(2, (int)((b - a) / 13));
                    for (int s = 0; s < setas; s++)
                    {
                        double sx = a + (b - a) * (s + 0.5) / setas;
                        using (var p = new Pen(Color.FromArgb((s & 3) == fase ? 255 : 90, cl), F(1.8)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(p, new[] { new PointF(F(sx - 2.5), F(yc - 5)), new PointF(F(sx + 2.5), F(yc)), new PointF(F(sx - 2.5), F(yc + 5)) });
                    }
                    if (ultimo && salto >= 0) Meio(g, "+" + Formas.Ms(salto), fForte, Cor.Ouro, (a + b) / 2, yc + 14);
                }
                using (var p = new SolidBrush(Cor.Caixa)) g.FillEllipse(p, R(x - 14, yc - 14, 28, 28));
                using (var p = new Pen(c, F(2))) g.DrawEllipse(p, R(x - 14, yc - 14, 28, 28));
                string dentro = n.Nos.Count > 1 ? n.Nos.Count.ToString() : "";
                if (dentro != "") Meio(g, dentro, fMini, Cor.Texto, x, yc - 8); else Ponto(g, c, x - 4, yc - 4, 8);
                Meio(g, n.Nome.ToString(), fForte, Cor.Texto, x, yc + 18);
                string sub = i == 0 ? L.T("aqui", "here") : n.Ms < 0 || n.Nivel == Nivel.Ruim && i != 1 && srv < 0 ? L.T("sem resposta", "no reply") : n.Ms < 1 ? "< 1 ms" : Formas.Ms(n.Ms);
                Meio(g, sub, fMini, Cor.Ouro, x, yc + 35);
                if (n.Dono != "") Meio(g, n.Dono, fMini, Cor.Fraco, x, yc + 51);
                if (rato != null && n.Nos.Count > 0 && R(x - passo / 2, yc - 18, passo, 88).Contains(rato.Value)) { sob = n; xSob = x; }
                x += passo * (ultimo ? 1.8 : 1);
            }
            if (sob != null) Balao(g, sob, xSob);
        }

        /// <summary>Lista cada nó do trecho sob o mouse.</summary>
        void Balao(Graphics g, Trecho t, double x)
        {
            double w = 250, h = 40 + t.Nos.Count * 19, bx = Math.Max(24, Math.Min(x - w / 2, 976 - w)), by = 462;
            h = Math.Min(h, Altura - by - 8);
            using (var p = Formas.Redondo(R(bx, by, w, h), F(10)))
            using (var b = new SolidBrush(Cor.Caixa))
            using (var l = new Pen(Cor.OuroEscuro, k)) { g.FillPath(b, p); g.DrawPath(l, p); }
            Escrever(g, t.Nos.Count == 1 ? L.T("1 nó nesta parte", "1 hop in this part") : t.Nos.Count + L.T(" nós nesta parte", " hops in this part"), fForte, Cor.Texto, bx + 14, by + 9);
            for (int i = 0; i < t.Nos.Count && 40 + i * 19 < h - 12; i++)
            {
                var n = t.Nos[i]; double y = by + 32 + i * 19;
                Escrever(g, n.Ttl + ".", fMini, Cor.Fraco, bx + 14, y);
                Escrever(g, n.Ip == null ? L.T("não responde (é normal)", "does not reply (normal)") : n.Ip.ToString(), fMini, n.Ip == null ? Cor.Fraco : Cor.Texto, bx + 38, y);
                if (n.Ms >= 0) Direita(g, n.Ms < 1 ? "< 1 ms" : Formas.Ms(n.Ms), fMini, Cor.Ouro, bx + w - 14, y);
            }
        }

        void Grafico(Graphics g)
        {
            Cartao(g, 20, 474, 644, 236);
            Escrever(g, L.T("Últimos 5 minutos", "Last 5 minutes"), fSecao, Cor.Texto, 38, 487);
            string l2 = L.T("Até o provedor", "To your provider");
            double x2 = 644 - Largura(g, l2, fMini), x1 = x2 - 34 - Largura(g, L.T("Servidor do jogo", "Game server"), fMini);
            Ponto(g, Cor.Ouro, x1 - 14, 494, 8); Escrever(g, L.T("Servidor do jogo", "Game server"), fMini, Cor.Fraco, x1, 490);
            Ponto(g, Cor.Lilas, x2 - 14, 494, 8); Escrever(g, l2, fMini, Cor.Fraco, x2, 490);

            var a = mon.Servidor.Desde(Janela);
            var b = mon.Cloudflare.Desde(Janela);
            double max = a.Concat(b).Select(p => p.Value).DefaultIfEmpty(0).Max();
            double topo = Math.Max(300, Math.Ceiling(Math.Min(max, 1100) * 1.05 / 150) * 150);
            var area = R(74, 522, 572, 168);
            using (var p = new Pen(Color.FromArgb(52, 37, 82), k))
                for (int i = 0; i <= 3; i++)
                {
                    float y = area.Bottom - area.Height * i / 3;
                    g.DrawLine(p, area.Left, y, area.Right, y);
                    Direita(g, (topo * i / 3).ToString("0"), fMini, Cor.Fraco, 64, y / k - 8);
                }
            Curva(g, area, b, topo, Cor.Lilas, false);
            Curva(g, area, a, topo, Cor.Ouro, true);
            Mira(g, area, a, topo);
        }

        float XDe(RectangleF area, DateTime quando)
        {
            return Math.Max(area.Left, (float)(area.Right - (DateTime.UtcNow - quando).TotalSeconds / Janela * area.Width));
        }

        void Curva(Graphics g, RectangleF area, List<KeyValuePair<DateTime, double>> pts, double topo, Color cor, bool preencher)
        {
            var trecho = new List<PointF>();
            Action soltar = () =>
            {
                if (trecho.Count > 1)
                {
                    if (preencher)
                    {
                        var poli = new List<PointF>(trecho) { new PointF(trecho.Last().X, area.Bottom), new PointF(trecho[0].X, area.Bottom) };
                        using (var br = new LinearGradientBrush(new RectangleF(area.X, area.Y - 1, area.Width, area.Height + 2),
                            Color.FromArgb(85, cor), Color.FromArgb(0, cor), 90f)) g.FillPolygon(br, poli.ToArray());
                    }
                    using (var p = new Pen(cor, F(2.2)) { LineJoin = LineJoin.Round }) g.DrawLines(p, trecho.ToArray());
                }
                trecho.Clear();
            };
            foreach (var q in pts)
            {
                float x = XDe(area, q.Key);
                if (q.Value < 0)
                {
                    soltar();
                    using (var v = new SolidBrush(Cor.Vermelho)) g.FillRectangle(v, x - F(1), area.Bottom - F(10), F(2.5), F(10));
                    continue;
                }
                trecho.Add(new PointF(x, (float)(area.Bottom - Math.Min(q.Value, topo) / topo * area.Height)));
            }
            soltar();
        }

        /// <summary>Mostra hora e valor da medição sob o mouse.</summary>
        void Mira(Graphics g, RectangleF area, List<KeyValuePair<DateTime, double>> pts, double topo)
        {
            if (rato == null || !area.Contains(rato.Value) || pts.Count == 0) return;
            var q = pts.OrderBy(p => Math.Abs(XDe(area, p.Key) - rato.Value.X)).First();
            float x = XDe(area, q.Key);
            using (var p = new Pen(Color.FromArgb(130, Cor.Texto), k) { DashStyle = DashStyle.Dash }) g.DrawLine(p, x, area.Top, x, area.Bottom);
            string s = q.Key.ToLocalTime().ToString("HH:mm:ss") + "   " + (q.Value < 0 ? L.T("sem resposta", "no reply") : Formas.Ms(q.Value));
            double w = Largura(g, s, fMini) + 20, bx = Math.Min(x / k + 8, area.Right / k - w);
            using (var p = Formas.Redondo(R(bx, area.Top / k, w, 26), F(8)))
            using (var b = new SolidBrush(Cor.Borda)) g.FillPath(b, p);
            Escrever(g, s, fMini, Cor.Texto, bx + 10, area.Top / k + 5);
        }

        void Detalhes(Graphics g)
        {
            Cartao(g, 680, 474, 300, 236);
            Escrever(g, L.T("Detalhes", "Details"), fSecao, Cor.Texto, 698, 487);
            var s = mon.Servidor;
            var m = s.Resumir(60);
            var linhas = new[]
            {
                new[] { L.T("Ping medido pelo jogo", "Ping measured by the game"), Formas.Ms(mon.PingNoJogo) },
                new[] { L.T("Média", "Average"), Formas.Ms(s.Media) },
                new[] { L.T("Menor e maior", "Lowest and highest"), s.Boas == 0 ? "—" : s.Menor.ToString("0") + L.T(" e ", " and ") + Formas.Ms(s.Maior) },
                new[] { L.T("Oscilação", "Jitter"), Formas.Ms(m.Oscilacao) },
                new[] { L.T("Sem resposta", "Unanswered"), s.Total == 0 ? "—" : s.Falhas.ToString("0.0") + "%" },
                new[] { L.T("Entrada da rede", "Network entry"), Cidades.Nome(mon.Sonda.Entrada) },
                new[] { L.T("Conexão do PC", "PC connection"), !mon.Rede.Achou ? "—" : mon.Rede.WiFi ? "Wi-Fi" : L.T("Cabo", "Cable") },
                new[] { L.T("Uso do jogo", "Game usage"), mon.RamJogoGb < 0 ? "—" : (mon.CpuJogo < 0 ? "" : "CPU " + mon.CpuJogo.ToString("0") + "%, ") + mon.RamJogoGb.ToString("0.0") + " GB" },
            };
            for (int i = 0; i < linhas.Length; i++)
            {
                double y = 516 + i * 23.5;
                Escrever(g, linhas[i][0], fMini, Cor.Fraco, 698, y);
                Direita(g, linhas[i][1], fForte, i == 0 ? Cor.Ouro : Cor.Texto, 962, y - 1);
            }
        }

        void Acontecimentos(Graphics g)
        {
            Cartao(g, 20, 724, 960, 124);
            Escrever(g, L.T("O que aconteceu", "What happened"), fSecao, Cor.Texto, 38, 736);
            var t = DateTime.Now - mon.Inicio;
            Direita(g, L.T("Monitorando há ", "Monitoring for ") + (t.TotalHours >= 1 ? (int)t.TotalHours + " h " : "") + t.Minutes + " min", fMini, Cor.Fraco, 962, 738);
            var ult = mon.Eventos;
            ult.Reverse();
            for (int i = 0; i < Math.Min(3, ult.Count); i++)
            {
                double y = 764 + i * 25;
                Escrever(g, ult[i].Quando.ToString("HH:mm:ss"), fMini, Cor.Fraco, 38, y + 1);
                Ponto(g, Cor.De(ult[i].Nivel), 106, y + 5, 8);
                Escrever(g, ult[i].Texto.ToString(), fNormal, ult[i].Nivel >= Nivel.Atencao ? Cor.Texto : Cor.Fraco, 124, y - 1);
            }
        }
    }
}
