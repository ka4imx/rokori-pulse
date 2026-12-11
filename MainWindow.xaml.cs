using System.Collections.ObjectModel; using System.IO; using System.Windows; using System.Windows.Controls; using System.Windows.Media;
namespace RokoriPulse;
public partial class MainWindow : Window {
  record Row(string Time, string Name, string Label, Brush Color, string Message);
  readonly ObservableCollection<Row> _activity = new(); readonly ObservableCollection<string> _avail = new();
  readonly HashSet<string> _seen = new(); readonly ApiClient _api = new();
  readonly Dictionary<string, TextBlock> _stat = new(); readonly ManualResetEventSlim _run = new(true);
  CancellationTokenSource? _cts; DateTime _start; int _total; readonly Dictionary<Outcome, int> _n = new();
  static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RokoriPulse");
  static readonly string HistoryFile = Path.Combine(DataDir, "history.csv");

  public MainWindow() {
    InitializeComponent(); Directory.CreateDirectory(DataDir);
    Activity.ItemsSource = _activity; AvailableList.ItemsSource = _avail;
    foreach (var k in new[] { "Checked", "Available", "Taken", "Invalid", "Errors", "Per min", "Session" }) {
      var v = new TextBlock { Text = "0", FontSize = 26, FontWeight = FontWeights.SemiBold };
      var sp = new StackPanel(); sp.Children.Add(new TextBlock { Text = k, Foreground = (Brush)FindResource("Muted") }); sp.Children.Add(v);
      Stats.Children.Add(new Border { Background = (Brush)FindResource("Card"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16), Margin = new Thickness(0, 0, 10, 0), Child = sp });
      _stat[k] = v;
    }
    new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background, (_, _) => Tick(), Dispatcher).Start();
  }

  async void Start_Click(object s, RoutedEventArgs e) {
    if (!double.TryParse(IntervalBox.Text, out var iv) || iv < 0.5) { StatusText.Text = "Interval must be ≥ 0.5 s"; return; }
    if (!DateTime.TryParse(BirthdayBox.Text, out _)) { StatusText.Text = "Birthday must be YYYY-MM-DD"; return; }
    int.TryParse(LengthBox.Text, out var len); len = Math.Clamp(len, 3, 20);
    string pat = PatternBox.Text, pre = PrefixBox.Text, suf = SuffixBox.Text, bday = BirthdayBox.Text;
    _cts = new(); _run.Set(); _start = DateTime.Now; SetState("Checking", true);
    try {
      while (true) {
        await Task.Run(() => _run.Wait(_cts.Token));
        string name; int guard = 0;
        do name = Generator.Make(pat, len, pre, suf); while (!_seen.Add(name) && ++guard < 1000);
        if (guard >= 1000) { StatusText.Text = "Pattern space exhausted"; break; }
        var r = await _api.CheckAsync(name, bday, _cts.Token); Show(r);
        await Task.Delay(TimeSpan.FromSeconds(iv), _cts.Token);
      }
    } catch (OperationCanceledException) { }
    SetState("Stopped", false);
  }

  void Show(Result r) {
    _total++; _n[r.Outcome] = _n.GetValueOrDefault(r.Outcome) + 1;
    var (label, color) = r.Outcome switch { Outcome.Available => ("AVAILABLE", "#3DDC84"), Outcome.Taken => ("TAKEN", "#FF5C5C"), Outcome.Invalid => ("INVALID", "#FFB547"), _ => ("ERROR", "#8A8F98") };
    _activity.Insert(0, new(r.At.ToString("HH:mm:ss"), r.Name, label, (Brush)new BrushConverter().ConvertFrom(color)!, r.Message));
    if (_activity.Count > 500) _activity.RemoveAt(500);
    if (r.Outcome == Outcome.Available) { _avail.Insert(0, r.Name); System.Media.SystemSounds.Asterisk.Play(); }
    try { File.AppendAllText(HistoryFile, $"{r.At:o},{r.Name},{label},\"{r.Message.Replace("\"", "'")}\"\n"); } catch { }
  }

  void Tick() {
    _stat["Checked"].Text = _total.ToString();
    _stat["Available"].Text = _n.GetValueOrDefault(Outcome.Available).ToString(); _stat["Taken"].Text = _n.GetValueOrDefault(Outcome.Taken).ToString();
    _stat["Invalid"].Text = _n.GetValueOrDefault(Outcome.Invalid).ToString(); _stat["Errors"].Text = _n.GetValueOrDefault(Outcome.Error).ToString();
    if (_cts is { IsCancellationRequested: false }) { var el = DateTime.Now - _start;
      _stat["Session"].Text = el.ToString(@"hh\:mm\:ss"); _stat["Per min"].Text = (el.TotalMinutes > 0 ? _total / el.TotalMinutes : 0).ToString("0.0"); }
  }

  void SetState(string st, bool running) { StatusText.Text = st; StartBtn.IsEnabled = !running; PauseBtn.IsEnabled = StopBtn.IsEnabled = running; PauseBtn.Content = "Pause"; }
  void Pause_Click(object s, RoutedEventArgs e) {
    if (_run.IsSet) { _run.Reset(); PauseBtn.Content = "Resume"; StatusText.Text = "Paused"; } else { _run.Set(); PauseBtn.Content = "Pause"; StatusText.Text = "Checking"; }
  }
  void Stop_Click(object s, RoutedEventArgs e) => _cts?.Cancel();
  void CopyAll_Click(object s, RoutedEventArgs e) { if (_avail.Count > 0) { Clipboard.SetText(string.Join(Environment.NewLine, _avail)); StatusText.Text = "Copied all available"; } }
  void CopyOne_Click(object s, System.Windows.Input.MouseButtonEventArgs e) { if (AvailableList.SelectedItem is string n) { Clipboard.SetText(n); StatusText.Text = $"Copied {n}"; } }
  void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
  void Close_Click(object s, RoutedEventArgs e) { _cts?.Cancel(); Close(); }
}
