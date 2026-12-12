using System.Windows.Input; using System.IO; using System.Windows.Controls.Primitives; using System.Collections.ObjectModel; using System.ComponentModel; using System.Windows; using System.Windows.Controls;
using System.Windows.Data; using System.Windows.Media; using System.Windows.Media.Animation; using System.Windows.Threading;
namespace RokoriPulse;

public class AvailItem : INotifyPropertyChanged {
  public string Name { get; init; } = ""; public string Found { get; init; } = ""; bool _fav;
  public bool Fav { get => _fav; set { _fav = value; PropertyChanged?.Invoke(this, new(nameof(Star))); } }
  public string Star => _fav ? "★" : "☆"; public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow : Window {
    // Public receiving addresses shown on the Donate tab.
    static readonly (string Coin, string Address)[] Wallets = { ("Bitcoin", "bc1pp5e5560ta2645cg66459u2sywct6eacl5rykg29f88uvvsvsp8eq00k6nu"), ("Ethereum", "0x04afe294d28f926000b4b9367e5cd9651c6fbf52"), ("Solana", "H2f1jGJz1FgmmsuaP7A6bBkhuh5WDBUPPEioTZzUzoM7") };
    record Row(string Time, string Name, string Label, Brush Color, string Message);
    readonly Settings S = Settings.Load(); readonly ApiClient _api = new();
    readonly ObservableCollection<Row> _activity = new(); readonly ObservableCollection<AvailItem> _avail = new();
    readonly HashSet<string> _seen = new(); readonly Dictionary<string, TextBlock> _stat = new(); readonly Dictionary<Outcome, int> _n = new();
    readonly ManualResetEventSlim _run = new(true); CancellationTokenSource? _cts; DateTime _start; int _total; bool _quitting;
    System.Windows.Forms.NotifyIcon? _tray;

    private static async Task CopyToClipboard(string text) {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Clipboard text cannot be empty.");
        Exception? lastError = null;
        for (int attempt = 0; attempt < 5; attempt++) {
            try {
                Clipboard.SetText(text);
                return;
            } catch (System.Runtime.InteropServices.ExternalException ex) {
                lastError = ex;
                await Task.Delay(100 * (attempt + 1));
            }
        }
        throw new InvalidOperationException("Unable to access the Windows clipboard.", lastError);
    }

  public MainWindow() {
    InitializeComponent(); Theme.Apply(S.Theme, S.Accent);
    Activity.ItemsSource = _activity; AvailList.ItemsSource = _avail;
    foreach (var k in new[] { "Checked", "Available", "Taken", "Invalid", "Errors", "Per min", "Session" }) {
      var v = new TextBlock { Text = "0", FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new(0, 4, 0, 0) };
      var sp = new StackPanel(); sp.Children.Add(new TextBlock { Text = k.ToUpper(), FontSize = 11, Foreground = Res("Muted") }); sp.Children.Add(v);
      Stats.Children.Add(Card(sp, new(0, 0, 10, 0))); _stat[k] = v;
    }
    foreach (var m in new[] { "Pattern", "Random", "Name ideas", "My list" }) {
      var b = new Button { Content = m, Tag = m, Style = (Style)FindResource("Btn"), Padding = new(12, 6, 12, 6) };
      b.Click += (_, _) => { S.Mode = m; S.Save(); PaintModes(); }; ModeBar.Children.Add(b);
    }
    PaintModes();
    foreach (var (icon, page) in new[] { ("◧", "Dashboard"), ("✓", "Available"), ("☰", "My list"), ("◐", "Themes"), ("♥", "Donate"), ("☷", "History"), ("⚙", "Settings") }) {
      var b = new Button { Content = $"{icon}   {page}", Style = (Style)FindResource("Nav") }; b.Click += (_, _) => Show(page); Nav.Children.Add(b);
    }
    LogoHost.Content = Brand.Logo(28); _api.RateLimited += d => Toast($"Rate limited, waiting {d.TotalSeconds:0}s");
    for (int i = 0; i < 60; i++) _buckets.Add(0);
    new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Render, (_, _) => Animate(), Dispatcher).Start();
    Show("Dashboard"); SetupTray();
    new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background, (_, _) => Tick(), Dispatcher).Start();
  }

  Brush Res(string k) => (Brush)FindResource(k);
  Border Card(UIElement c, Thickness m) => new Border { Style = (Style)FindResource("CardS"), Padding = new(16), Margin = m, Child = c };
  void PaintModes() { foreach (Button b in ModeBar.Children) { b.Style = (Style)FindResource((string)b.Tag == S.Mode ? "Primary" : "Btn"); b.Padding = new(12, 6, 12, 6); } }

  void Show(string page) {
    PageTitle.Text = page; DashPage.Visibility = page == "Dashboard" ? Visibility.Visible : Visibility.Collapsed;
    AvailPage.Visibility = page == "Available" ? Visibility.Visible : Visibility.Collapsed;
    HistPage.Visibility = page == "History" ? Visibility.Visible : Visibility.Collapsed; if (page == "History") LoadHistory();
    FormPage.Visibility = page is "Dashboard" or "Available" or "History" ? Visibility.Collapsed : Visibility.Visible;
    for (int i = 0; i < Nav.Children.Count; i++) { var b = (Button)Nav.Children[i]; if (((string)b.Content).EndsWith(page)) b.SetResourceReference(BackgroundProperty, "Card"); else b.Background = Brushes.Transparent; }
    Form.Children.Clear();
    if (page == "My list") {
      Hint("Paste usernames, one per line. Choose the “My list” mode on the Dashboard to check them.");
      var t = new TextBox { Text = S.MyList, AcceptsReturn = true, Height = 420, FontFamily = new("Cascadia Mono, Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
      t.TextChanged += (_, _) => { S.MyList = t.Text; S.Save(); }; Form.Children.Add(t);
    } else if (page == "Themes") {
      Hint("Pick a theme, then optionally override its accent color with a hex code like #FF5C8A.");
      var grid = new UniformGrid { Columns = 2 };
      foreach (var (name, c) in Theme.Presets) {
        var sw = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var hex in c) sw.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new(6), Margin = new(0, 0, 6, 0), BorderBrush = Brushes.Gray, BorderThickness = new(.5), Background = (Brush)new BrushConverter().ConvertFrom(hex)! });
        var sp = new StackPanel(); sp.Children.Add(new TextBlock { Text = name + (S.Theme == name ? "  ✓" : ""), FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 10) }); sp.Children.Add(sw);
        var b = new Button { Style = (Style)FindResource("Btn"), Padding = new(0), Margin = new(0, 0, 10, 10), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        b.Content = Card(sp, new(0)); b.Click += (_, _) => { S.Theme = name; S.Accent = ""; S.Save(); Theme.Apply(name, ""); Show("Themes"); }; grid.Children.Add(b);
      }
      Form.Children.Add(grid); Field("Custom accent (hex)", S.Accent, v => { if (v == "" || Theme.IsHex(v)) { S.Accent = v; Theme.Apply(S.Theme, v); PaintModes(); } });
    } else if (page == "Donate") {
        Hint("Rokori Pulse is free. If it helps you, a tip keeps it going. Only send on the network named.");
        foreach (var (coin, addr) in Wallets) {
            var dp = new DockPanel();
            var copy = new Button { Content = "Copy", Style = (Style)FindResource("Btn"), IsEnabled = !string.IsNullOrWhiteSpace(addr), VerticalAlignment = VerticalAlignment.Center };
            copy.Click += async (_, _) => {
                try {
                    await CopyToClipboard(addr);
                    Toast($"{coin} address copied!");
                } catch {
                    Toast("Couldn't access clipboard. Try again.");
                }
            };
            DockPanel.SetDock(copy, Dock.Right);
            dp.Children.Add(copy);
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = coin, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBox { Text = string.IsNullOrWhiteSpace(addr) ? "Not set" : addr, IsReadOnly = true, IsTabStop = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Res("Muted"), FontFamily = new FontFamily("Cascadia Mono"), FontSize = 12, TextWrapping = TextWrapping.Wrap, IsReadOnlyCaretVisible = true, Padding = new Thickness(0), Margin = new Thickness(0, 4, 8, 0), Cursor = System.Windows.Input.Cursors.IBeam });
            dp.Children.Add(sp);
            Form.Children.Add(Card(dp, new Thickness(0, 0, 0, 10)));
        }
    } else if (page == "Settings") {
      Section("Generator");
      Field("Pattern  (C = consonant, V = vowel, L = any letter, D = digit)", S.Pattern, v => S.Pattern = v);
      Field("Length for Random / Name ideas (3–20)", S.Length.ToString(), v => { if (int.TryParse(v, out var n)) S.Length = Math.Clamp(n, 3, 20); });
      Field("Prefix", S.Prefix, v => S.Prefix = v); Field("Suffix", S.Suffix, v => S.Suffix = v);
      Section("Checking");
      Field("Seconds between checks (minimum 0.5)", S.Interval.ToString(), v => { if (double.TryParse(v, out var d)) S.Interval = Math.Max(0.5, d); });
      Field("Birthday sent to the API (YYYY-MM-DD)", S.Birthday, v => { if (DateTime.TryParse(v, out _)) S.Birthday = v; });
      Field("Timeout per request (seconds)", S.Timeout.ToString(), v => { if (int.TryParse(v, out var n)) S.Timeout = Math.Clamp(n, 3, 60); });
      Field("Retries on errors / rate limits", S.Retries.ToString(), v => { if (int.TryParse(v, out var n)) S.Retries = Math.Clamp(n, 0, 8); });
      Section("Behavior");
      Toggle("Play a sound when a name is available", S.Sound, v => S.Sound = v);
      Toggle("Closing the window keeps it running in the tray", S.TrayOnClose, v => S.TrayOnClose = v);
    }
    var target = page switch { "Dashboard" => (FrameworkElement)DashPage, "Available" => AvailPage, "History" => HistPage, _ => FormPage };
    target.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
    var tr = new TranslateTransform(); target.RenderTransform = tr;
    tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
  }
  void Hint(string t) => Form.Children.Add(new TextBlock { Text = t, Foreground = Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 14) });
  void Section(string t) => Form.Children.Add(new TextBlock { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new(0, 14, 0, 8) });
  void Field(string label, string val, Action<string> set) {
    Form.Children.Add(new TextBlock { Text = label, Foreground = Res("Muted"), Margin = new(0, 6, 0, 4) });
    var t = new TextBox { Text = val, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 };
    t.TextChanged += (_, _) => { set(t.Text.Trim()); S.Save(); }; Form.Children.Add(t);
  }
  void Toggle(string label, bool val, Action<bool> set) {
    var c = new CheckBox { Content = label, IsChecked = val, Margin = new(0, 6, 0, 6) }; c.SetResourceReference(ForegroundProperty, "Text");
    c.Click += (_, _) => { set(c.IsChecked == true); S.Save(); }; Form.Children.Add(c);
  }

  async void Start_Click(object s, RoutedEventArgs e) {
    var list = new Queue<string>(S.MyList.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct());
    if (S.Mode == "My list" && list.Count == 0) { Toast("Your list is empty. Add names on the My list tab."); return; }
    _cts = new(); _run.Set(); _start = DateTime.Now; SetState("Checking", true);
    try {
      while (true) {
        await Task.Run(() => _run.Wait(_cts.Token));
        string? name = null;
        if (S.Mode == "My list") { while (list.Count > 0 && !_seen.Add(name = list.Dequeue())) name = null; if (name == null) { Toast("Finished your list"); break; } }
        else { for (int g = 0; g < 1000 && name == null; g++) { var n = S.Mode switch { "Random" => Generator.Make("", S.Length, S.Prefix, S.Suffix),
            "Name ideas" => Generator.Pronounceable(S.Length, S.Prefix, S.Suffix), _ => Generator.Make(S.Pattern, S.Length, S.Prefix, S.Suffix) }; if (_seen.Add(n)) name = n; }
          if (name == null) { Toast("No new names left for this pattern"); break; } }
        Add(await _api.CheckAsync(name, S.Birthday, S.Timeout, S.Retries, _cts.Token));
        await Task.Delay(TimeSpan.FromSeconds(S.Interval), _cts.Token);
      }
    } catch (OperationCanceledException) { }
    SetState("Stopped", false);
  }

  void Add(Result r) {
    _total++; _bucket++; _n[r.Outcome] = _n.GetValueOrDefault(r.Outcome) + 1;
    var (label, color) = r.Outcome switch { Outcome.Available => ("AVAILABLE", "#3DDC84"), Outcome.Taken => ("TAKEN", "#FF6B6B"), Outcome.Invalid => ("INVALID", "#FFB547"), _ => ("ERROR", "#8A8F98") };
    _activity.Insert(0, new(r.At.ToString("HH:mm:ss"), r.Name, label, ColorFor(label), r.Message));
    if (_activity.Count > 500) _activity.RemoveAt(500);
    if (r.Outcome == Outcome.Available) {
      _avail.Insert(0, new AvailItem { Name = r.Name, Found = r.At.ToString("MMM d, HH:mm"), Fav = S.Favorites.Contains(r.Name) });
      if (S.Sound) System.Media.SystemSounds.Asterisk.Play();
      Pop("✓ Available", r.Name, true);
      var sc = new ScaleTransform(1, 1); _stat["Available"].RenderTransform = sc; _stat["Available"].RenderTransformOrigin = new(0, .5);
      var pop = new DoubleAnimation(1.35, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut } };
      sc.BeginAnimation(ScaleTransform.ScaleXProperty, pop); sc.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }
    try { Directory.CreateDirectory(Settings.Dir); File.AppendAllText(Path.Combine(Settings.Dir, "history.csv"), $"{r.At:o},{r.Name},{label},\"{r.Message.Replace("\"", "'")}\"\n"); } catch { }
  }

  readonly Dictionary<string, double> _shown = new(), _target = new(); readonly List<int> _buckets = new(); int _bucket, _ticks; List<Row> _hist = new();
  void Tick() {
    _target["Checked"] = _total; _target["Available"] = _n.GetValueOrDefault(Outcome.Available); _target["Taken"] = _n.GetValueOrDefault(Outcome.Taken);
    _target["Invalid"] = _n.GetValueOrDefault(Outcome.Invalid); _target["Errors"] = _n.GetValueOrDefault(Outcome.Error);
    if (_cts is { IsCancellationRequested: false }) { var el = DateTime.Now - _start;
      _stat["Session"].Text = el.ToString(@"hh\:mm\:ss"); _target["Per min"] = el.TotalMinutes > 0 ? _total / el.TotalMinutes : 0; }
    if (++_ticks % 10 == 0) { _buckets.RemoveAt(0); _buckets.Add(_bucket); _bucket = 0; DrawChart(); }
  }
  // Counts glide toward their new value instead of jumping.
  void Animate() {
    foreach (var (k, t) in _target) { var v = _shown.GetValueOrDefault(k); if (v == t) continue;
      v += (t - v) * .2; if (Math.Abs(t - v) < .05) v = t; _shown[k] = v;
      _stat[k].Text = k == "Per min" ? v.ToString("0.0") : Math.Round(v).ToString(); }
  }
  void Chart_Resized(object s, SizeChangedEventArgs e) => DrawChart();
  void DrawChart() {
    double w = Chart.ActualWidth, h = Chart.ActualHeight; if (w < 10 || _buckets.Count == 0) return;
    int max = Math.Max(1, _buckets.Max()); var pts = new PointCollection();
    for (int i = 0; i < _buckets.Count; i++) pts.Add(new(i * w / (_buckets.Count - 1), h - 4 - _buckets[i] * (h - 16) / max));
    ChartLine.Points = pts; var f = pts.Clone(); f.Add(new(w, h)); f.Add(new(0, h)); ChartFill.Points = f;
  }
  static Brush ColorFor(string l) => (Brush)new BrushConverter().ConvertFrom(l switch { "AVAILABLE" => "#3DDC84", "TAKEN" => "#FF6B6B", "INVALID" => "#FFB547", _ => "#8A8F98" })!;
  void LoadHistory() {
    _hist = new(); var f = Path.Combine(Settings.Dir, "history.csv");
    try { if (File.Exists(f)) foreach (var l in File.ReadLines(f).Reverse().Take(20000)) { var p = l.Split(',', 4);
        if (p.Length == 4 && DateTime.TryParse(p[0], out var t)) _hist.Add(new(t.ToString("MM/dd HH:mm"), p[1], p[2], ColorFor(p[2]), p[3].Trim('"'))); } } catch { }
    HistList.ItemsSource = _hist; HistSearch_Changed(this, null!);
  }
  void HistSearch_Changed(object s, TextChangedEventArgs e) { var q = HistSearch.Text.Trim();
    CollectionViewSource.GetDefaultView(_hist).Filter = o => q == "" || ((Row)o).Name.Contains(q, StringComparison.OrdinalIgnoreCase) || ((Row)o).Label.Contains(q, StringComparison.OrdinalIgnoreCase); }
  void Pop(string title, string msg, bool good = false) {
    var sp = new StackPanel(); sp.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = good ? ColorFor("AVAILABLE") : Res("Text") });
    if (msg != "") sp.Children.Add(new TextBlock { Text = msg, FontSize = 15, FontFamily = new("Cascadia Mono, Consolas"), Margin = new(0, 3, 0, 0) });
    var b = Card(sp, new(0, 8, 0, 0)); var tt = new TranslateTransform(340, 0); b.RenderTransform = tt; Toasts.Children.Add(b);
    if (Toasts.Children.Count > 4) Toasts.Children.RemoveAt(0);
    tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(340, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .3 } });
    var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(good ? 5 : 3) };
    timer.Tick += (_, _) => { timer.Stop(); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)); a.Completed += (_, _) => Toasts.Children.Remove(b); b.BeginAnimation(OpacityProperty, a); };
    timer.Start();
  }

  void SetState(string st, bool running) {
    StatusText.Text = "● " + st; StatusText.Foreground = running ? Res("Accent") : Res("Muted");
    StartBtn.IsEnabled = !running; PauseBtn.IsEnabled = StopBtn.IsEnabled = running; PauseBtn.Content = "❚❚  Pause";
  }
  void Pause_Click(object s, RoutedEventArgs e) {
    if (_run.IsSet) { _run.Reset(); PauseBtn.Content = "▶  Resume"; StatusText.Text = "● Paused"; }
    else { _run.Set(); PauseBtn.Content = "❚❚  Pause"; StatusText.Text = "● Checking"; }
  }
  void Stop_Click(object s, RoutedEventArgs e) { _cts?.Cancel(); _run.Set(); }
  void Toast(string msg) => Pop(msg, "");

  void CopyAll_Click(object s, RoutedEventArgs e) { if (_avail.Count > 0) { Clipboard.SetText(string.Join(Environment.NewLine, _avail.Select(a => a.Name))); Toast($"Copied {_avail.Count} names"); } }
  void CopyOne_Click(object s, RoutedEventArgs e) { var n = (string)((Button)s).Tag; Clipboard.SetText(n); Toast($"Copied {n}"); }
  void Star_Click(object s, RoutedEventArgs e) {
    var it = (AvailItem)((Button)s).Tag; it.Fav = !it.Fav;
    if (it.Fav) S.Favorites.Add(it.Name); else S.Favorites.Remove(it.Name); S.Save();
    _avail.Remove(it); _avail.Insert(it.Fav ? 0 : _avail.Count(a => a.Fav), it);
  }
  void Search_Changed(object s, TextChangedEventArgs e) =>
    CollectionViewSource.GetDefaultView(_avail).Filter = o => ((AvailItem)o).Name.Contains(SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase);
  void Export_Click(object s, RoutedEventArgs e) {
    var d = new Microsoft.Win32.SaveFileDialog { FileName = "available.txt", Filter = "Text|*.txt" };
    if (d.ShowDialog() == true) { File.WriteAllLines(d.FileName, _avail.Select(a => a.Name)); Toast("Exported"); }
  }

  void SetupTray() {
    _tray = new() { Icon = new System.Drawing.Icon(Application.GetResourceStream(new Uri("pack://application:,,,/icon.ico")).Stream), Text = "Rokori Pulse", Visible = true };
    _tray.DoubleClick += (_, _) => Restore();
    _tray.ContextMenuStrip = new(); _tray.ContextMenuStrip.Items.Add("Open", null, (_, _) => Restore());
    _tray.ContextMenuStrip.Items.Add("Quit", null, (_, _) => { _quitting = true; Close(); });
  }
  void Restore() { Show(); WindowState = WindowState.Normal; Activate(); }
  protected override void OnClosing(CancelEventArgs e) {
    if (!_quitting && S.TrayOnClose) { e.Cancel = true; Hide(); return; }
    _cts?.Cancel(); _tray?.Dispose(); base.OnClosing(e);
  }
  void OnStateChanged(object? s, EventArgs e) { Root.Margin = new(WindowState == WindowState.Maximized ? 7 : 0); MaxBtn.Content = WindowState == WindowState.Maximized ? "❐" : "☐"; }
  void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
  void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
  void Close_Click(object s, RoutedEventArgs e) => Close();
}
