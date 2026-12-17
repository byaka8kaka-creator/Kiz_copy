using System;
using System.ComponentModel;
using System.Drawing.Printing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace KizCopy;

public partial class SettingsWindow : Window
{
    public Settings Result { get; private set; }

    public SettingsWindow(Settings initial)
    {
        InitializeComponent();
        Result = initial;
        Refresh(this, new RoutedEventArgs());
        W.Text = initial.Label.Width.ToString();
        H.Text = initial.Label.Height.ToString();
        SizeBox.Text = initial.Label.Size.ToString();
        X.Text = initial.Label.X.ToString();
        Y.Text = initial.Label.Y.ToString();
        TimeoutBox.Text = initial.Timeout.ToString();
        SecondsBox.Text = initial.Seconds.ToString();
        AutoBox.IsChecked = initial.Auto;
        SoundBox.IsChecked = initial.Sound;
        ShowPreview(this, new RoutedEventArgs());
    }

    void Refresh(object sender, RoutedEventArgs e)
    {
        try
        {
            var name = Printers.SelectedItem as string ?? Result.Printer;
            Printers.ItemsSource = PrinterSettings.InstalledPrinters.Cast<string>().Order().ToArray();
            Printers.SelectedItem = name;
        }
        catch (Exception ex) { Error(ex); }
    }

    static double Number(TextBox field) =>
        double.Parse(field.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);

    Label ReadLabel() => new(Number(W), Number(H), Number(SizeBox), Number(X), Number(Y));

    Settings Read()
    {
        var settings = new Settings(Printers.SelectedItem as string ?? "", ReadLabel(),
            int.Parse(TimeoutBox.Text), int.Parse(SecondsBox.Text), SoundBox.IsChecked == true,
            AutoBox.IsChecked == true);
        settings.Validate();
        return settings;
    }

    void Center(object sender, RoutedEventArgs e)
    {
        X.Text = Y.Text = "0";
        ShowPreview(sender, e);
    }

    void ShowPreview(object sender, RoutedEventArgs e)
    {
        try
        {
            var paper = ReadLabel();
            var matrix = Printing.Sample();
            var p = paper.Fit(matrix.Width, 203);
            double scale = 120 / Math.Max(paper.Width, paper.Height);
            Sheet.Width = paper.Width * scale;
            Sheet.Height = paper.Height * scale;
            double dot = scale * 25.4 / 203;
            Sample.Width = Sample.Height = (p.Side + 2*p.Pitch) * dot;
            Canvas.SetLeft(Sample, (p.Left - p.Pitch) * dot);
            Canvas.SetTop(Sample, (p.Top - p.Pitch) * dot);
            Sample.Source = Printing.Preview(matrix);
        }
        catch (Exception ex) { Error(ex); }
    }

    async void Test(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = Read();
            IsEnabled = false;
            await Task.Run(() => Printing.Send(settings, Printing.Sample()));
            IsEnabled = true;
            MessageBox.Show(this, "Тестовое задание отправлено в очередь Windows.", Title);
        }
        catch (Exception ex) { IsEnabled = true; Error(ex); }
    }

    void CheckClose(object? sender, CancelEventArgs e) => e.Cancel = !IsEnabled;

    void Save(object sender, RoutedEventArgs e)
    {
        try
        {
            Result = Read();
            Result.Save();
            DialogResult = true;
        }
        catch (Exception ex) { Error(ex); }
    }

    void Error(Exception ex) => MessageBox.Show(this, ex is FormatException or OverflowException
        ? "Проверьте числовые значения." : ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
}
