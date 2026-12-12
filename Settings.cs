using System.IO; using System.Text.Json; using System.Windows; using System.Windows.Media;
namespace RokoriPulse;
public class Settings {
  public string Theme { get; set; } = "Violet"; public string Accent { get; set; } = "";
  public string Mode { get; set; } = "Pattern"; public string Pattern { get; set; } = "CVCVC"; public int Length { get; set; } = 5;
  public string Prefix { get; set; } = ""; public string Suffix { get; set; } = ""; public double Interval { get; set; } = 1.5;
  public string Birthday { get; set; } = "2000-01-01"; public int Timeout { get; set; } = 10; public string Word { get; set; } = ""; public string WordPos { get; set; } = "Start"; public int LenMax { get; set; } = 0; public int Threads { get; set; } = 2; public int Retries { get; set; } = 4;
  public bool Sound { get; set; } = true; public bool TrayOnClose { get; set; } = true; public string MyList { get; set; } = "";
  public List<string> Favorites { get; set; } = new();
  public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RokoriPulse");
  static string FilePath => Path.Combine(Dir, "settings.json");
  public static Settings Load() { try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); } catch { return new(); } }
  public void Save() { try { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this)); } catch { } }
}
public static class Theme {
  // Bg, Side, Card, Line, Accent
  public static readonly Dictionary<string, string[]> Presets = new() {
    ["Violet"] = new[] { "#0B0B0F", "#101015", "#16161D", "#26262F", "#7C6CFF" },
    ["Navy"] = new[] { "#0A0F1A", "#0E1524", "#131C2E", "#22304A", "#22D3EE" },
    ["Emerald"] = new[] { "#111213", "#161718", "#1C1D1F", "#2C2E31", "#34D399" },
    ["Matrix"] = new[] { "#020503", "#040A06", "#08120B", "#12301A", "#00FF66" },
    ["Rose"] = new[] { "#0F0A0D", "#150E12", "#1C1218", "#33202B", "#FF5C8A" },
    ["Amber"] = new[] { "#0D0B07", "#13100A", "#1A150D", "#332A18", "#FFB020" },
    ["Mono"] = new[] { "#000000", "#0A0A0A", "#121212", "#262626", "#FFFFFF" } };
  public static bool IsHex(string? s) => s != null && System.Text.RegularExpressions.Regex.IsMatch(s, "^#[0-9A-Fa-f]{6}$");
  public static void Apply(string preset, string accent) {
    var p = Presets.GetValueOrDefault(preset) ?? Presets["Violet"]; var keys = new[] { "Bg", "Side", "Card", "Line", "Accent" };
    for (int i = 0; i < 5; i++) Set(keys[i], i == 4 && IsHex(accent) ? accent : p[i]);
    var a = (Color)ColorConverter.ConvertFromString(IsHex(accent) ? accent : p[4]);
    var r = Application.Current.Resources; Color A(byte al) => Color.FromArgb(al, a.R, a.G, a.B);
    r["Glow"] = new System.Windows.Media.Effects.DropShadowEffect { Color = a, BlurRadius = 22, ShadowDepth = 0, Opacity = .55 };
    r["CardGlow"] = new System.Windows.Media.Effects.DropShadowEffect { Color = a, BlurRadius = 30, ShadowDepth = 0, Opacity = .12 };
    r["CardEdge"] = new LinearGradientBrush(A(0x66), ((SolidColorBrush)r["Line"]).Color, 45);
    r["BgGlow"] = new RadialGradientBrush(A(0x38), A(0));
    r["SweepBrush"] = new LinearGradientBrush(new GradientStopCollection { new(A(0), 0), new(a, .5), new(A(0), 1) }, 0);
    r["AccentFade"] = new LinearGradientBrush(A(0x55), A(0), 90);
    Application.Current.Resources["OnAccent"] = new SolidColorBrush(a.R * .3 + a.G * .59 + a.B * .11 > 160 ? Colors.Black : Colors.White);
  }
  static void Set(string k, string hex) => Application.Current.Resources[k] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}
