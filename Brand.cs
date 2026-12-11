using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Animation; using System.Windows.Shapes;
namespace RokoriPulse;
public static class Brand {
  // Logo: a heartbeat line inside a glowing ring.
  public static FrameworkElement Logo(double size) {
    var g = new Grid { Width = 32, Height = 32 };
    var ring = new Ellipse { StrokeThickness = 2.2, Margin = new Thickness(1) }; ring.SetResourceReference(Shape.StrokeProperty, "Accent");
    var line = new Polyline { StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, Points = PointCollection.Parse("7,16 11.5,16 14,10.5 17.5,22 20,13.5 22,16 25,16") };
    line.SetResourceReference(Shape.StrokeProperty, "Text");
    g.Children.Add(ring); g.Children.Add(line); g.SetResourceReference(UIElement.EffectProperty, "Glow");
    return new Viewbox { Width = size, Height = size, Child = g };
  }
}
public partial class App : Application {
  protected override async void OnStartup(StartupEventArgs e) {
    base.OnStartup(e); ShutdownMode = ShutdownMode.OnExplicitShutdown;
    var s = Settings.Load(); Theme.Apply(s.Theme, s.Accent);
    var logo = Brand.Logo(88);
    logo.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(650)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; sp.Children.Add(logo);
    sp.Children.Add(new TextBlock { Text = "Rokori Pulse", FontSize = 22, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) });
    var card = new Border { CornerRadius = new CornerRadius(18), Child = sp, BorderThickness = new Thickness(1), Margin = new Thickness(30) };
    card.SetResourceReference(Border.BackgroundProperty, "Bg"); card.SetResourceReference(Border.BorderBrushProperty, "CardEdge"); card.SetResourceReference(UIElement.EffectProperty, "CardGlow");
    var splash = new Window { Width = 380, Height = 300, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
      ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false, Content = card };
    splash.Show(); var main = new RokoriPulse.MainWindow(); await Task.Delay(1300);
    MainWindow = main; ShutdownMode = ShutdownMode.OnMainWindowClose; main.Show(); splash.Close();
  }
}
