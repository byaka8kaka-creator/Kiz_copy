using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KizCopy;

public partial class MainWindow : Window
{
    Settings config = new();
    readonly ScanBuffer buffer = new();
    readonly PrintGuard guard = new();
    readonly Queue<Mark> jobs = new();
    readonly DispatcherTimer timeout = new();
    readonly DispatcherTimer indicator = new() { Interval = TimeSpan.FromMilliseconds(200) };
    bool paused, busy, configuring, caps, failed;
    int sent, errors, repeats, revision;
    string failureDetails = "";
    bool Accept => IsActive && WindowState != WindowState.Minimized && !configuring &&
                   !paused && config.Printer.Length > 0;
    const string Blue = "#DFEEFF", Green = "#D2F5E9", Red = "#FFE1E0", Yellow = "#FFEDC3";

    public MainWindow()
    {
        InitializeComponent();
        try { config = Settings.Load(); }
        catch (Exception ex) { MessageBox.Show("Настройте принтер заново. " + ex.Message, "Настройки"); }
        timeout.Tick += (_, _) => Finish();
        indicator.Tick += (_, _) => ShowLayout();
        Apply();
    }

    void Apply()
    {
        paused = !config.Auto || failed;
        Printer.Text = config.Printer.Length == 0 ? "Принтер не выбран" : config.Printer;
        Paper.Text = $"{config.Label.Width} × {config.Label.Height} мм";
        timeout.Interval = TimeSpan.FromMilliseconds(config.Timeout);
        Ready();
    }

    void BannerText(string title, string detail, string color)
    {
        revision++;
        TitleText.Text = title;
        Detail.Text = detail;
        Banner.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    void ShowLayout()
    {
        LanguageBadge.Text = Keyboard.IsKeyToggled(Key.CapsLock) ? "CAPS LOCK" :
            Layout.English ? "ENG" : "Нужна ENG";
    }

    void Ready()
    {
        Pause.Content = paused ? "Продолжить" : "Пауза";
        Pause.IsEnabled = config.Printer.Length != 0;
        ShowLayout();
        if (failed)
            BannerText("Печать остановлена", failureDetails, Red);
        else if (!Pause.IsEnabled)
            BannerText("Выберите принтер", "Откройте настройки и выполните тестовую печать.", Blue);
        else if (paused)
            BannerText("Автопечать приостановлена", "Новые сканирования не принимаются.", "#DEE6EE");
        else if (!Layout.English)
            MissingLayout();
        else
            BannerText("Готов к сканированию", "Отсканируйте КИЗ товара", Blue);
    }

    void MissingLayout() => BannerText("Нужна раскладка ENG",
        "Добавьте в Windows английскую (США) клавиатуру US и вернитесь в приложение.", Red);

    void ActivateScan(object? sender, EventArgs e)
    {
        if (configuring) return;
        Layout.Switch();
        indicator.Start();
        Focus();
        Ready();
    }

    void DeactivateScan(object? sender, EventArgs e)
    {
        indicator.Stop();
        ClearScan();
    }

    void ClearScan()
    {
        timeout.Stop();
        buffer.Clear();
        caps = false;
    }

    void KeyPressed(object sender, KeyEventArgs e)
    {
        if (!Accept) return;
        if (e.Key == Key.J && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            Finish();
        }
        else if (e.Key is Key.Return or Key.Tab or Key.LineFeed)
        {
            e.Handled = true;
            Finish();
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && e.Key == Key.OemCloseBrackets)
        {
            e.Handled = true;
            Add(Mark.GS.ToString());
        }
        else if (e.Key == Key.Escape)
            ClearScan();
        else if (e.Key is Key.Back or Key.Delete or Key.Space)
        {
            e.Handled = true;
            Add(" ");
        }
    }

    void TextReceived(object sender, TextCompositionEventArgs e)
    {
        e.Handled = true;
        if (!Accept) return;
        foreach (char c in e.Text)
        {
            if (c is '\r' or '\n' or '\t') Finish();
            else Add(c.ToString());
        }
    }

    void Add(string chunk)
    {
        caps |= Keyboard.IsKeyToggled(Key.CapsLock);
        buffer.Add(chunk, Layout.English);
        timeout.Stop();
        timeout.Start();
    }

    void Warn(string message, string help, bool repeat = false)
    {
        if (repeat) Repeats.Text = (++repeats).ToString();
        else Errors.Text = (++errors).ToString();
        BannerText(message, help, repeat ? Yellow : Red);
        if (config.Sound) SystemSounds.Exclamation.Play();
    }

    void Finish()
    {
        timeout.Stop();
        if (!Accept) { ClearScan(); return; }
        var (status, code) = buffer.Finish(Layout.English);
        bool hadCaps = caps;
        caps = false;
        if (status == Outcome.Empty) return;
        if (status == Outcome.Layout)
        {
            bool switched = Layout.Switch();
            ShowLayout();
            Warn("Ошибка раскладки", "Установлена ENG. Отсканируйте товар повторно.");
            if (!switched) MissingLayout();
            return;
        }
        if (hadCaps) { Warn("Включён Caps Lock", "Выключите Caps Lock и повторите сканирование."); return; }
        if (code == null) { Warn("Код не принят", "Проверьте КИЗ и повторите сканирование."); return; }
        if (!guard.Reserve(code, Environment.TickCount64, config.Seconds))
        {
            Warn("Повторное сканирование", "Этот КИЗ уже принят. Повторная печать заблокирована.", true);
            return;
        }
        jobs.Enqueue(code);
        BannerText("Отправка на печать", code.Gtin, Blue);
        QueueSize.Text = $"Заданий: {jobs.Count}";
        if (!busy) _ = Drain();
    }

    async Task Drain()
    {
        busy = true;
        Options.IsEnabled = Reset.IsEnabled = false;
        while (jobs.TryPeek(out var code))
        {
            int before = revision;
            try
            {
                var matrix = await Task.Run(() =>
                {
                    var image = code.Encode();
                    Printing.Send(config, image);
                    return image;
                });
                jobs.Dequeue();
                guard.Sent(code, Environment.TickCount64);
                Sent.Text = (++sent).ToString();
                Preview.Source = Printing.Preview(matrix);
                Last.Text = $"GTIN  {code.Gtin}";
                Info.Text = $"{code.Profile}    •    {DateTime.Now:HH:mm:ss}    •    В очереди Windows";
                if (before == revision && !paused && jobs.Count == 0)
                    BannerText("Отправлено на печать", "Можно сканировать следующий товар", Green);
                if (config.Sound) SystemSounds.Asterisk.Play();
            }
            catch (Exception ex)
            {
                failed = paused = true;
                ClearScan();
                Pause.Content = "Продолжить";
                int skipped = jobs.Count - 1;
                jobs.Clear();
                guard.CancelPending();
                failureDetails = $"{ex.Message} GTIN {code.Gtin}. Проверьте очередь Windows. " +
                    $"Пропущено следующих заданий: {skipped}. Автоповтора нет.";
                Warn("Печать остановлена", failureDetails);
            }
        }
        QueueSize.Text = "";
        Options.IsEnabled = Reset.IsEnabled = true;
        busy = false;
    }

    void Configure(object sender, RoutedEventArgs e)
    {
        configuring = true;
        ClearScan();
        var dialog = new SettingsWindow(config) { Owner = this };
        if (dialog.ShowDialog() == true) { config = dialog.Result; Apply(); }
        configuring = false;
        ActivateScan(this, EventArgs.Empty);
    }

    void Toggle(object sender, RoutedEventArgs e)
    {
        ClearScan();
        failed = false;
        paused = !paused;
        Layout.Switch();
        Ready();
    }

    void ResetCounts(object sender, RoutedEventArgs e)
    {
        sent = errors = repeats = 0;
        Sent.Text = Errors.Text = Repeats.Text = "0";
    }

    void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!busy) return;
        e.Cancel = true;
        BannerText("Выполняется печать", "Дождитесь отправки заданий перед закрытием.", Yellow);
    }
}
