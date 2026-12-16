// Instalador com assistente da Tradução Terraforming Mars (WinForms, C# 5 / .NET Framework 4).
// A tradução vai embutida (traducao.bin.gz) e é aplicada ao data.unity3d do próprio usuário;
// nenhum arquivo do jogo é distribuído. Ver build_installer.sh.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Tradução Terraforming Mars")]
[assembly: AssemblyProduct("Tradução Terraforming Mars")]
[assembly: AssemblyDescription("Instalador da tradução não oficial para português do Brasil")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Setup
{
    public const string Version = "1.0";
    public const string Product = "Tradução Terraforming Mars";
    public const string GameFolderName = "Terraforming Mars";
    public const string Exe = "TerraformingMars.exe";
    public const string DataRel = "TerraformingMars_Data";
    public const string Bundle = "data.unity3d";
    public const string BackupName = "data.unity3d.original_backup";
    public const string MarkName = "data.unity3d.traducao_ptbr";
    public const string UninstallerName = "Desinstalar_Traducao_Terraforming_Mars.exe";
    public const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Traducao_Terraforming_Mars";

    public static bool IsGameDir(string dir)
    {
        return File.Exists(Path.Combine(dir, Exe)) && File.Exists(Path.Combine(dir, DataRel, Bundle));
    }

    public static string FindGameRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            path = path.Trim().Trim('"');
            string child = Path.Combine(path, GameFolderName);
            if (Directory.Exists(child) && IsGameDir(child)) return Path.GetFullPath(child);
            DirectoryInfo d = new DirectoryInfo(path);
            for (int i = 0; i < 5 && d != null; i++, d = d.Parent)
                if (IsGameDir(d.FullName)) return d.FullName;
        }
        catch { }
        return null;
    }

    static void AddReg(List<string> list, RegistryKey hive, string key, string value)
    {
        try
        {
            using (RegistryKey k = hive.OpenSubKey(key))
            {
                string v = k == null ? null : k.GetValue(value) as string;
                if (!string.IsNullOrEmpty(v)) list.Add(v.Replace('/', '\\'));
            }
        }
        catch { }
    }

    static List<string> SteamLibraries()
    {
        List<string> roots = new List<string>();
        AddReg(roots, Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
        AddReg(roots, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        AddReg(roots, Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
        roots.Add(@"C:\Program Files (x86)\Steam");
        List<string> libs = new List<string>(roots);
        foreach (string r in roots)
        {
            try
            {
                string vdf = Path.Combine(r, @"steamapps\libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            catch { }
        }
        return libs;
    }

    public static string DetectGame()
    {
        List<string> cands = new List<string>();
        cands.Add(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location));
        foreach (string lib in SteamLibraries())
            cands.Add(Path.Combine(lib, "steamapps", "common", GameFolderName));
        foreach (string c in cands)
        {
            string g = FindGameRoot(c);
            if (g != null) return g;
        }
        return null;
    }

    static string DataDir(string game) { return Path.Combine(game, DataRel); }
    static string BundlePath(string game) { return Path.Combine(DataDir(game), Bundle); }
    static string BackupPath(string game) { return Path.Combine(DataDir(game), BackupName); }
    static string MarkPath(string game) { return Path.Combine(DataDir(game), MarkName); }

    public static string Sha1(string file)
    {
        using (SHA1 h = SHA1.Create())
        using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            return BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "");
    }

    // O data.unity3d atual é o que esta tradução gravou?
    public static bool IsInstalled(string game)
    {
        if (game == null) return false;
        try
        {
            string mark = MarkPath(game), bundle = BundlePath(game);
            if (!File.Exists(mark) || !File.Exists(BackupPath(game))) return false;
            string[] v = File.ReadAllText(mark).Trim().Split('|');
            return v.Length >= 2 && new FileInfo(bundle).Length.ToString() == v[0] && Sha1(bundle) == v[1];
        }
        catch { return false; }
    }

    public static bool GameRunning()
    {
        return Process.GetProcessesByName("TerraformingMars").Length > 0;
    }

    public static void Install(string game, bool register, Action<int, string> progress)
    {
        if (GameRunning()) throw new Exception("O Terraforming Mars está aberto. Feche o jogo e tente novamente.");
        string bundle = BundlePath(game), backup = BackupPath(game), mark = MarkPath(game);

        progress(2, "Verificando o arquivo do jogo...");
        if (!IsInstalled(game))
        {
            // O arquivo atual é o original (instalação nova ou jogo atualizado pela Steam).
            progress(5, "Fazendo backup do arquivo original (" + Bundle + ")...");
            File.Copy(bundle, backup + ".tmp", true);
            if (File.Exists(backup)) File.Delete(backup);
            File.Move(backup + ".tmp", backup);
        }
        else progress(5, "Tradução anterior encontrada: será atualizada a partir do backup original.");

        progress(12, "Carregando a tradução...");
        Dictionary<string, string> pt = Patcher.LoadTranslation();

        string tmp = bundle + ".tmp";
        int n = Patcher.PatchBundle(backup, tmp, pt, progress);
        if (n < 100) { File.Delete(tmp); throw new Exception("Poucos textos encontrados para traduzir (" + n + "). A versão do jogo pode ser incompatível."); }

        progress(92, "Substituindo o arquivo do jogo...");
        File.Copy(tmp, bundle, true);
        File.Delete(tmp);
        File.WriteAllText(mark, new FileInfo(bundle).Length + "|" + Sha1(bundle) + "|" + Version);
        progress(94, n + " textos traduzidos.");

        progress(95, "Copiando o desinstalador...");
        string self = Assembly.GetExecutingAssembly().Location;
        string un = Path.Combine(game, UninstallerName);
        if (!string.Equals(Path.GetFullPath(self), Path.GetFullPath(un), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, un, true);

        if (register)
        {
            progress(97, "Registrando em Aplicativos instalados do Windows...");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKey))
            {
                k.SetValue("DisplayName", Product);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Tradução de fãs (não oficial)");
                k.SetValue("InstallLocation", game);
                k.SetValue("DisplayIcon", Path.Combine(game, Exe));
                k.SetValue("UninstallString", "\"" + un + "\" /uninstall \"" + game + "\"");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)(new FileInfo(backup).Length / 1024), RegistryValueKind.DWord);
            }
        }
        progress(100, "Concluído.");
    }

    public static void Uninstall(string game, bool silent)
    {
        string self = Assembly.GetExecutingAssembly().Location;
        if (FindGameRoot(game) == null) game = FindGameRoot(Path.GetDirectoryName(self));
        if (game == null)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RegKey))
                    if (k != null) game = FindGameRoot(k.GetValue("InstallLocation") as string);
            }
            catch { }
        }
        if (game == null) game = DetectGame();
        string title = "Desinstalar - " + Product;
        if (game == null)
        {
            if (!silent) MessageBox.Show("Não encontrei a pasta do jogo.\nNa Steam, use \"Verificar integridade dos arquivos\" para voltar ao original.",
                title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Environment.ExitCode = 2;
            return;
        }
        if (!silent && MessageBox.Show("Remover a " + Product + " do jogo em:\n\n" + game + "\n\nO jogo voltará ao texto original em inglês.",
                title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (GameRunning())
        {
            if (!silent) MessageBox.Show("Feche o Terraforming Mars e tente novamente.", title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Environment.ExitCode = 3;
            return;
        }

        string backup = BackupPath(game);
        try
        {
            if (IsInstalled(game)) File.Copy(backup, BundlePath(game), true);
            // se o jogo já foi atualizado pela Steam, o arquivo atual é original: só limpa o backup
            if (File.Exists(backup)) File.Delete(backup);
            if (File.Exists(MarkPath(game))) File.Delete(MarkPath(game));
        }
        catch (Exception ex)
        {
            if (!silent) MessageBox.Show("Não foi possível restaurar o arquivo original:\n" + ex.Message +
                "\n\nNa Steam, use \"Verificar integridade dos arquivos\".", title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.ExitCode = 1;
            return;
        }
        try { Registry.CurrentUser.DeleteSubKeyTree(RegKey, false); } catch { }

        string un = Path.Combine(game, UninstallerName);
        if (File.Exists(un))
        {
            if (string.Equals(Path.GetFullPath(self), Path.GetFullPath(un), StringComparison.OrdinalIgnoreCase))
            {
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & del /f /q \"" + un + "\"");
                psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            else { try { File.Delete(un); } catch { } }
        }
        if (!silent) MessageBox.Show("Tradução removida com sucesso.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}

class Wizard : Form
{
    const int W = 620, H = 440, BodyTop = 66, FootTop = 390;
    static readonly Color Rust = Color.FromArgb(120, 34, 14), Orange = Color.FromArgb(232, 110, 48), Teal = Color.FromArgb(118, 226, 207);

    Font fNormal = new Font("Segoe UI", 9f);
    Font fBold = new Font("Segoe UI", 9.5f, FontStyle.Bold);
    Font fBig = new Font("Segoe UI", 15f, FontStyle.Bold);

    Panel header;
    Label hTitle, hSub;
    Button bBack, bNext, bCancel;
    List<Panel> pages = new List<Panel>();
    int cur;

    TextBox tbPath, tbLog;
    Label lbStatus, lbReady, lbStep;
    CheckBox cbReg;
    ProgressBar pb;
    string game;
    bool busy;

    static readonly string[,] Headers = {
        { "", "" },
        { "Informações", "Leia antes de continuar." },
        { "Pasta do jogo", "Onde o Terraforming Mars está instalado?" },
        { "Pronto para instalar", "Confira as opções e clique em Instalar." },
        { "Instalando", "Aguarde enquanto a tradução é aplicada." },
        { "", "" },
    };

    public Wizard()
    {
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = Setup.Product;
        ClientSize = new Size(W, H);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = fNormal;
        BackColor = SystemColors.Control;
        try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { }

        header = new Panel { Bounds = new Rectangle(0, 0, W, BodyTop - 2), BackColor = Color.White };
        hTitle = new Label { Location = new Point(20, 12), AutoSize = true, Font = fBold };
        hSub = new Label { Location = new Point(34, 36), AutoSize = true };
        header.Controls.Add(hTitle);
        header.Controls.Add(hSub);
        Controls.Add(header);
        Controls.Add(new Label { Bounds = new Rectangle(0, BodyTop - 2, W, 2), BorderStyle = BorderStyle.Fixed3D });
        Controls.Add(new Label { Bounds = new Rectangle(0, FootTop, W, 2), BorderStyle = BorderStyle.Fixed3D });

        bBack = new Button { Text = "< Voltar", Bounds = new Rectangle(W - 330, FootTop + 14, 95, 28) };
        bNext = new Button { Text = "Avançar >", Bounds = new Rectangle(W - 230, FootTop + 14, 95, 28) };
        bCancel = new Button { Text = "Cancelar", Bounds = new Rectangle(W - 115, FootTop + 14, 95, 28) };
        bBack.Click += delegate { ShowPage(cur - 1); };
        bNext.Click += delegate { Next(); };
        bCancel.Click += delegate { Close(); };
        Controls.AddRange(new Control[] { bBack, bNext, bCancel });
        Controls.Add(new Label { Text = Setup.Product + " v" + Setup.Version, Location = new Point(14, FootTop + 20), AutoSize = true, ForeColor = SystemColors.GrayText });
        AcceptButton = bNext;

        game = Setup.DetectGame();
        BuildWelcome();
        BuildInfo();
        BuildFolder();
        BuildReady();
        BuildProgress();
        BuildFinish();
        foreach (Panel p in pages) Controls.Add(p);
        ShowPage(0);
    }

    Panel NewPage(bool full)
    {
        Panel p = new Panel { Bounds = full ? new Rectangle(0, 0, W, FootTop) : new Rectangle(0, BodyTop, W, FootTop - BodyTop), Visible = false };
        if (full) p.BackColor = Color.White;
        pages.Add(p);
        return p;
    }

    Panel Band()
    {
        Panel band = new Panel { Bounds = new Rectangle(0, 0, 170, FootTop) };
        band.Paint += delegate(object s, PaintEventArgs e)
        {
            Rectangle r = band.ClientRectangle;
            Graphics g = e.Graphics;
            using (LinearGradientBrush br = new LinearGradientBrush(r, Color.FromArgb(12, 14, 26), Color.FromArgb(40, 20, 22), 90f))
                g.FillRectangle(br, r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Random rnd = new Random(7);
            using (SolidBrush star = new SolidBrush(Color.FromArgb(170, 255, 255, 255)))
                for (int i = 0; i < 40; i++) g.FillEllipse(star, rnd.Next(170), rnd.Next(FootTop), 2, 2);
            // Marte
            Rectangle planet = new Rectangle(-40, 210, 230, 230);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(planet);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterPoint = new PointF(planet.X + 150, planet.Y + 60);
                    pg.CenterColor = Orange;
                    pg.SurroundColors = new Color[] { Rust };
                    g.FillPath(pg, gp);
                }
            }
            using (Font f1 = new Font("Segoe UI", 12f, FontStyle.Bold))
            using (Font f2 = new Font("Segoe UI", 19f, FontStyle.Bold))
            using (SolidBrush tb = new SolidBrush(Teal))
            using (SolidBrush wb = new SolidBrush(Color.White))
            {
                g.DrawString("Tradução", f1, tb, 16, 26);
                g.DrawString("TERRA-\nFORMING\nMARS", f2, wb, 12, 50);
            }
        };
        return band;
    }

    Label AddLabel(Panel p, string text, int x, int y, int w, int h)
    {
        Label l = new Label { Text = text, Bounds = new Rectangle(x, y, w, h) };
        p.Controls.Add(l);
        return l;
    }

    void BuildWelcome()
    {
        Panel p = NewPage(true);
        p.Controls.Add(Band());
        AddLabel(p, "Bem-vindo ao instalador da\n" + Setup.Product, 190, 24, 410, 60).Font = fBig;
        AddLabel(p, "Este assistente vai instalar a tradução em português do Brasil\n" +
                "do Terraforming Mars (Steam).\n\n" +
                "A tradução é aplicada ao arquivo de textos do jogo. Antes disso,\n" +
                "o instalador guarda uma cópia do original, que é restaurada se\n" +
                "você desinstalar a tradução.\n\n" +
                "Feche o jogo antes de continuar.\n\n" +
                "Clique em Avançar para continuar.", 192, 100, 410, 220);
        if (Setup.IsInstalled(game))
        {
            LinkLabel ll = new LinkLabel { Text = "A tradução já está instalada. Clique aqui para removê-la.", Bounds = new Rectangle(192, 340, 410, 20) };
            ll.LinkClicked += delegate { Setup.Uninstall(game, false); ll.Visible = Setup.IsInstalled(game); };
            p.Controls.Add(ll);
        }
    }

    void BuildInfo()
    {
        Panel p = NewPage(false);
        TextBox tb = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White,
            Bounds = new Rectangle(20, 14, W - 40, FootTop - BodyTop - 28),
            Text = "O QUE ESTÁ TRADUZIDO\r\n" +
                   "  • Todas as cartas: nomes, efeitos, requisitos e textos de ambientação\r\n" +
                   "  • Corporações, prelúdios, Venus Next, Colônias e cartas promocionais\r\n" +
                   "  • Menus, opções, loja, conquistas e mensagens da partida\r\n" +
                   "  • Regras completas, tutoriais e dicas da interface\r\n\r\n" +
                   "CONTINUA EM INGLÊS\r\n" +
                   "  • Nomes próprios (Olympus Mons, Ecoline, Stratopolis...)\r\n" +
                   "  • Termos de uso, privacidade e créditos\r\n" +
                   "  • Telas da conta Asmodee (login, chat e notificações)\r\n\r\n" +
                   "COMO USAR\r\n" +
                   "  No jogo, deixe o idioma em English nas opções.\r\n" +
                   "  O português aparece no lugar do inglês.\r\n\r\n" +
                   "ATUALIZAÇÕES DO JOGO\r\n" +
                   "  Quando a Steam atualizar o jogo (ou você usar \"Verificar integridade\r\n" +
                   "  dos arquivos\"), o texto volta ao inglês. Basta rodar este instalador\r\n" +
                   "  de novo. Textos novos que a tradução ainda não conhece ficam em inglês.\r\n\r\n" +
                   "AVISO\r\n" +
                   "  Esta é uma tradução de fãs, não oficial, sem vínculo com a Asmodee,\r\n" +
                   "  a FryxGames ou a Lucky Hammers. É necessário possuir o jogo original.\r\n" +
                   "  Não altera nada do modo online: a verificação de versão continua igual."
        };
        p.Controls.Add(tb);
    }

    void BuildFolder()
    {
        Panel p = NewPage(false);
        AddLabel(p, "Selecione a pasta onde o jogo está instalado (a que contém o TerraformingMars.exe).\n" +
                "Na Steam: clique com o botão direito no jogo > Gerenciar > Ver arquivos locais.", 20, 16, W - 40, 40);
        tbPath = new TextBox { Bounds = new Rectangle(20, 66, W - 150, 24), Text = game ?? "" };
        Button bBrowse = new Button { Text = "Procurar...", Bounds = new Rectangle(W - 120, 64, 100, 27) };
        bBrowse.Click += delegate
        {
            using (FolderBrowserDialog fd = new FolderBrowserDialog())
            {
                fd.Description = "Escolha a pasta do Terraforming Mars";
                fd.ShowNewFolderButton = false;
                if (Directory.Exists(tbPath.Text)) fd.SelectedPath = tbPath.Text;
                if (fd.ShowDialog(this) == DialogResult.OK) tbPath.Text = fd.SelectedPath;
            }
        };
        lbStatus = AddLabel(p, "", 20, 104, W - 40, 80);
        tbPath.TextChanged += delegate { CheckPath(); };
        p.Controls.Add(tbPath);
        p.Controls.Add(bBrowse);
        CheckPath();
    }

    void CheckPath()
    {
        string g = Setup.FindGameRoot(tbPath.Text);
        game = g;
        if (g == null)
        {
            lbStatus.ForeColor = Color.Firebrick;
            lbStatus.Text = tbPath.Text.Trim().Length == 0
                ? "Informe a pasta do jogo."
                : "✗ O jogo não foi encontrado nesta pasta.\nEla precisa conter o TerraformingMars.exe e a pasta TerraformingMars_Data.";
        }
        else
        {
            lbStatus.ForeColor = Color.ForestGreen;
            lbStatus.Text = "✓ Jogo encontrado em:\n    " + g +
                (Setup.IsInstalled(g) ? "\n\nA tradução já está instalada: ela será atualizada." : "");
        }
        if (cur == 2) bNext.Enabled = g != null;
    }

    void BuildReady()
    {
        Panel p = NewPage(false);
        lbReady = AddLabel(p, "", 20, 16, W - 40, 180);
        cbReg = new CheckBox
        {
            Text = "Adicionar a \"Aplicativos instalados\" do Windows (para desinstalar por lá)",
            Checked = true, Bounds = new Rectangle(20, 210, W - 40, 24)
        };
        p.Controls.Add(cbReg);
    }

    void BuildProgress()
    {
        Panel p = NewPage(false);
        lbStep = AddLabel(p, "Preparando...", 20, 18, W - 40, 20);
        pb = new ProgressBar { Bounds = new Rectangle(20, 42, W - 40, 22) };
        tbLog = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White,
            Bounds = new Rectangle(20, 76, W - 40, FootTop - BodyTop - 92)
        };
        p.Controls.Add(pb);
        p.Controls.Add(tbLog);
    }

    void BuildFinish()
    {
        Panel p = NewPage(true);
        p.Controls.Add(Band());
        AddLabel(p, "Tradução instalada!", 190, 24, 410, 64).Font = fBig;
        AddLabel(p, "A " + Setup.Product + " foi instalada com sucesso.\n\n" +
                "Para jogar em português, abra o jogo e deixe o idioma em\n" +
                "English nas opções.\n\n" +
                "Se a Steam atualizar o jogo, rode este instalador de novo.\n\n" +
                "Para remover, use \"Aplicativos instalados\" do Windows ou o\n" +
                "arquivo " + Setup.UninstallerName + "\n" +
                "na pasta do jogo.\n\n" +
                "Boa terraformação!", 192, 100, 410, 250);
    }

    void ShowPage(int i)
    {
        if (i < 0 || i >= pages.Count) return;
        cur = i;
        for (int k = 0; k < pages.Count; k++) pages[k].Visible = k == i;
        bool full = i == 0 || i == pages.Count - 1;
        header.Visible = !full;
        hTitle.Text = Headers[i, 0];
        hSub.Text = Headers[i, 1];
        pages[i].BringToFront();
        bBack.Enabled = i >= 1 && i <= 3;
        bNext.Text = i == 3 ? "Instalar" : i == 5 ? "Concluir" : "Avançar >";
        bNext.Enabled = i != 4 && (i != 2 || game != null);
        bCancel.Enabled = i != 4;
        bCancel.Visible = i != 5;
        bBack.Visible = i != 5;
        if (i == 2) CheckPath();
        bNext.Focus();
    }

    void Next()
    {
        if (cur == 5) { Close(); return; }
        if (cur == 2)
        {
            if (game == null) return;
            lbReady.Text = "A tradução será aplicada em:\n    " + game + "\n\n" +
                "Arquivo modificado:\n    " + Setup.DataRel + "\\" + Setup.Bundle + "\n" +
                "Backup do original:\n    " + Setup.DataRel + "\\" + Setup.BackupName + "  (cerca de 130 MB)\n" +
                "Desinstalador:\n    " + Setup.UninstallerName + "\n\n" +
                (Setup.IsInstalled(game) ? "A tradução já instalada será substituída por esta versão.\n\n" : "") +
                "Feche o jogo e clique em Instalar.";
        }
        if (cur == 3)
        {
            if (Setup.GameRunning())
            {
                MessageBox.Show(this, "O Terraforming Mars está aberto. Feche o jogo e clique em Instalar de novo.",
                    "Jogo aberto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ShowPage(4); RunInstall(); return;
        }
        ShowPage(cur + 1);
    }

    void RunInstall()
    {
        busy = true;
        bool register = cbReg.Checked;
        string g = game;
        BackgroundWorker bw = new BackgroundWorker { WorkerReportsProgress = true };
        bw.DoWork += delegate { Setup.Install(g, register, delegate(int pct, string msg) { bw.ReportProgress(pct, msg); }); };
        bw.ProgressChanged += delegate(object s, ProgressChangedEventArgs e)
        {
            pb.Value = Math.Max(0, Math.Min(100, e.ProgressPercentage));
            string msg = e.UserState as string;
            if (msg == null) return;
            lbStep.Text = msg;
            tbLog.AppendText(msg + "\r\n");
        };
        bw.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
        {
            busy = false;
            if (e.Error != null)
            {
                tbLog.AppendText("\r\nERRO: " + e.Error.Message + "\r\n");
                lbStep.Text = "A instalação falhou.";
                MessageBox.Show(this, "Não foi possível instalar a tradução:\n\n" + e.Error.Message +
                    "\n\nVerifique se o jogo está fechado e tente novamente.", "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                bCancel.Text = "Fechar";
                bCancel.Enabled = true;
                bBack.Enabled = true;
                return;
            }
            ShowPage(5);
        };
        bw.RunWorkerAsync();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy) { e.Cancel = true; return; }
        if (cur > 0 && cur < 4 && e.CloseReason == CloseReason.UserClosing &&
            MessageBox.Show(this, "Deseja sair do instalador? A tradução não será instalada.", "Sair",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            e.Cancel = true;
        base.OnFormClosing(e);
    }
}

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        bool silent = Array.IndexOf(args, "/silent") >= 0;
        List<string> rest = new List<string>();
        foreach (string a in args) if (a != "/silent") rest.Add(a);

        if (rest.Count > 0 && rest[0] == "/uninstall")
        {
            if (!silent) Application.EnableVisualStyles();
            Setup.Uninstall(rest.Count > 1 ? rest[1] : null, silent);
            return Environment.ExitCode;
        }
        if (rest.Count > 0 && rest[0] == "/patch")
        {
            // Para testes: Instalador.exe /patch origem destino  (não mexe no jogo)
            int n = Patcher.PatchBundle(rest[1], rest[2], Patcher.LoadTranslation(), delegate { });
            Console.WriteLine(n);
            return 0;
        }
        if (silent)
        {
            string g = Setup.FindGameRoot(rest.Count > 0 ? rest[0] : null) ?? Setup.DetectGame();
            if (g == null) return 2;
            try { Setup.Install(g, true, delegate { }); return 0; }
            catch { return 1; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Wizard());
        return 0;
    }
}
