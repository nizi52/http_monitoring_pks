using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using HttpMonitor.Models;
using HttpMonitor.Services;
using Microsoft.Win32;
using System.Windows.Controls.Primitives;

namespace HttpMonitor
{
    public partial class MainWindow : Window
    {
        private readonly HttpServer _server = new();
        private readonly HttpClientService _client = new();
        private readonly LoadMonitor _loadMonitor = new();
        private readonly DispatcherTimer _uiTimer;
        private readonly ObservableCollection<RequestLogEntry> _logItems = new();
        private string _currentFilter = "ALL";
        private bool _chartByMinutes = true;
        private bool _isInitialized = false;

        public MainWindow()
        {
            InitializeComponent();
    
            // Подписываемся на событие Loaded
            this.Loaded += (s, e) => 
            {
                _isInitialized = true;
                SetupFilterButtons();
                RefreshFilter();  // Обновить фильтр после загрузки
                DrawChart();      // Отрисовать график после загрузки
            };
    
            LogsGrid.ItemsSource = _logItems;

            // Подписка на события сервера
            _server.OnRequest += OnServerRequest;
            _server.OnLog += OnServerLog;

            // Подписка на события клиента
            _client.OnRequest += OnClientRequest;

            // Таймер обновления UI каждые 2 секунды
            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _uiTimer.Tick += (_, _) => RefreshStats();
            _uiTimer.Start();
        }

        // ─── Обработчики событий сервера ─────────────────────────────────────

        private void OnServerRequest(RequestLogEntry entry)
        {
            _loadMonitor.Record(entry.Timestamp);
            Dispatcher.Invoke(() =>
            {
                if (ShouldShowEntry(entry))
                    _logItems.Insert(0, entry);
                RefreshStats();
            });
        }

        private void OnServerLog(string msg)
        {
            Dispatcher.Invoke(() => AppendSystemLog(msg));
        }

        private void OnClientRequest(RequestLogEntry entry)
        {
            _loadMonitor.Record(entry.Timestamp);
            Dispatcher.Invoke(() =>
            {
                if (ShouldShowEntry(entry))
                    _logItems.Insert(0, entry);
            });
        }

        // ─── Управление сервером ─────────────────────────────────────────────

        private void StartServer_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(PortInput.Text.Trim(), out int port) || port < 1 || port > 65535)
            {
                MessageBox.Show("Введите корректный порт (1–65535)", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                _server.Start(port, LogFileInput.Text.Trim());
                StartServerBtn.IsEnabled = false;
                StopServerBtn.IsEnabled = true;
                PortInput.IsEnabled = false;
                StatusIndicator.Fill = new SolidColorBrush(Color.FromRgb(35, 134, 54));
                ServerStatusText.Text = $"ЗАПУЩЕН : {port}";
                ServerStatusText.Foreground = new SolidColorBrush(Color.FromRgb(63, 185, 80));
                AppendSystemLog($"✅ Сервер запущен на порту {port}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось запустить сервер:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                AppendSystemLog($"❌ Ошибка запуска: {ex.Message}");
            }
        }

        private void StopServer_Click(object sender, RoutedEventArgs e)
        {
            _server.Stop();
            StartServerBtn.IsEnabled = true;
            StopServerBtn.IsEnabled = false;
            PortInput.IsEnabled = true;
            StatusIndicator.Fill = new SolidColorBrush(Color.FromRgb(125, 133, 144));
            ServerStatusText.Text = "ОСТАНОВЛЕН";
            ServerStatusText.Foreground = new SolidColorBrush(Color.FromRgb(125, 133, 144));
            AppendSystemLog("⏹ Сервер остановлен");
        }

        private void BrowseLogFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                FileName = "logs.txt"
            };
            if (dlg.ShowDialog() == true)
                LogFileInput.Text = dlg.FileName;
        }

        private void ExportLogs_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"export_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    _server.SaveAllLogsToFile(dlg.FileName);
                    AppendSystemLog($"💾 Логи экспортированы: {dlg.FileName}");
                    MessageBox.Show("Логи успешно экспортированы!", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка экспорта:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        // ─── HTTP-клиент ─────────────────────────────────────────────────────

        private void MethodCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RequestBodyInput == null) return;
            var selected = (MethodCombo.SelectedItem as ComboBoxItem)?.Content?.ToString();
            RequestBodyInput.IsEnabled = selected == "POST";
        }

        private void Preset_Click(object sender, RoutedEventArgs e)
        {
            var btn = (Button)sender;
            UrlInput.Text = btn.Tag?.ToString() ?? "";
        }

        private async void SendRequest_Click(object sender, RoutedEventArgs e)
        {
            string url = UrlInput.Text.Trim();
            if (string.IsNullOrEmpty(url))
            {
                MessageBox.Show("Введите URL", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SendRequestBtn.IsEnabled = false;
            ResponseOutput.Text = "Отправка запроса...";
            ResponseStatusText.Text = "...";
            ResponseTimeText.Text = "...";

            try
            {
                var method = (MethodCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "GET";
                string response;
                int statusCode;
                long elapsed;

                if (method == "POST")
                {
                    string body = RequestBodyInput.Text.Trim();
                    (response, statusCode, elapsed) = await _client.SendPostAsync(url, body);
                }
                else
                {
                    (response, statusCode, elapsed) = await _client.SendGetAsync(url);
                }

                ResponseOutput.Text = response;
                ResponseStatusText.Text = statusCode > 0 ? statusCode.ToString() : "Ошибка";
                ResponseStatusText.Foreground = statusCode >= 200 && statusCode < 300
                    ? new SolidColorBrush(Color.FromRgb(63, 185, 80))
                    : new SolidColorBrush(Color.FromRgb(218, 54, 51));
                ResponseTimeText.Text = $"{elapsed} мс";
                AppendSystemLog($"📡 {method} {url} → {statusCode} ({elapsed}мс)");
            }
            catch (Exception ex)
            {
                ResponseOutput.Text = $"Исключение: {ex.Message}";
            }
            finally
            {
                SendRequestBtn.IsEnabled = true;
            }
        }

        // ─── Фильтрация логов ─────────────────────────────────────────────────

        private void SetupFilterButtons()
        {
            var buttons = new[]
            {
                FilterAll,
                FilterGet,
                FilterPost,
                FilterOut
            };

            foreach (var btn in buttons)
            {
                btn.Width = 60;
                btn.Height = 28;
                btn.Margin = new Thickness(2);
                btn.Cursor = System.Windows.Input.Cursors.Hand;

                btn.Background = new SolidColorBrush(
                    Color.FromRgb(33, 38, 45));

                btn.BorderBrush = new SolidColorBrush(
                    Color.FromRgb(48, 54, 61));

                btn.Foreground = new SolidColorBrush(
                    Color.FromRgb(201, 209, 217));

                btn.BorderThickness = new Thickness(1);

                // Hover эффект
                btn.MouseEnter += (s, e) =>
                {
                    if (btn.IsChecked != true)
                    {
                        btn.Background =
                            new SolidColorBrush(
                                Color.FromRgb(48, 54, 61));
                    }
                };

                btn.MouseLeave += (s, e) =>
                {
                    if (btn.IsChecked != true)
                    {
                        btn.Background =
                            new SolidColorBrush(
                                Color.FromRgb(33, 38, 45));
                    }
                };

                // Checked эффект
                btn.Checked += (s, e) =>
                {
                    btn.Background =
                        new SolidColorBrush(
                            Color.FromRgb(31, 111, 235));

                    btn.Foreground =
                        new SolidColorBrush(Colors.White);
                };

                btn.Unchecked += (s, e) =>
                {
                    btn.Background =
                        new SolidColorBrush(
                            Color.FromRgb(33, 38, 45));

                    btn.Foreground =
                        new SolidColorBrush(
                            Color.FromRgb(201, 209, 217));
                };
            }

            // по умолчанию ALL выбран
            FilterAll.IsChecked = true;
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            var tb = (ToggleButton)sender;
            _currentFilter = tb.Tag?.ToString() ?? "ALL";

            // Сброс остальных с проверкой на null
            foreach (var btn in new[] { FilterAll, FilterGet, FilterPost, FilterOut })
            {
                if (btn != null && btn != tb) 
                    btn.IsChecked = false;
            }

            RefreshFilter();
        }

        private bool ShouldShowEntry(RequestLogEntry entry)
        {
            return _currentFilter switch
            {
                "GET" => entry.Method == "GET",
                "POST" => entry.Method == "POST",
                "OUT" => entry.Direction == "OUT",
                _ => true
            };
        }

        private void RefreshFilter()
        {
            _logItems.Clear();
            var all = _server.Log.Concat(_client.GetLog())
                               .OrderByDescending(e => e.Timestamp)
                               .Where(ShouldShowEntry);
            foreach (var e in all)
                _logItems.Add(e);
        }

        private void ClearLogs_Click(object sender, RoutedEventArgs e)
        {
            _logItems.Clear();
        }

        private void LogsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LogsGrid.SelectedItem is RequestLogEntry entry)
            {
                RequestDetailsBox.Text =
                    $"ID: {entry.Id}\n" +
                    $"Время: {entry.Timestamp:yyyy-MM-dd HH:mm:ss.fff}\n" +
                    $"Направление: {entry.Direction}\n" +
                    $"Метод: {entry.Method}\n" +
                    $"URL: {entry.Url}\n" +
                    $"Статус: {entry.StatusCode}\n" +
                    $"Время обработки: {entry.ProcessingTimeMs} мс\n\n" +
                    $"─── Заголовки ───\n{entry.Headers}\n" +
                    $"─── Тело запроса ───\n{(string.IsNullOrEmpty(entry.RequestBody) ? "(пусто)" : entry.RequestBody)}\n\n" +
                    $"─── Тело ответа ───\n{(string.IsNullOrEmpty(entry.ResponseBody) ? "(пусто)" : entry.ResponseBody)}";
            }
        }

        // ─── Статистика ───────────────────────────────────────────────────────

        private void RefreshStats()
        {
            if (!_server.IsRunning) return;
            var stats = _server.Stats;
            TotalReqText.Text = stats.TotalRequests.ToString();
            GetCountText.Text = stats.GetRequests.ToString();
            PostCountText.Text = stats.PostRequests.ToString();
            AvgTimeText.Text = $"{Math.Round(stats.AvgProcessingMs)}мс";
            UptimeText.Text = $"Время работы: {stats.UptimeDisplay}";

            DrawChart();
        }

        // ─── График ────────────────────────────────────────────────────────────

        private void ChartMode_Changed(object sender, RoutedEventArgs e) => DrawChart();
        private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawChart();

        private void DrawChart()
        {
            if (!_isInitialized) return;
            if (ChartCanvas == null || XAxisCanvas == null) return;
            
            ChartCanvas.Children.Clear();
            XAxisCanvas.Children.Clear();

            double w = ChartCanvas.ActualWidth;
            double h = ChartCanvas.ActualHeight;
            if (w < 10 || h < 10) return;

            var points = _chartByMinutes
                ? _loadMonitor.GetByMinutes(60)
                : _loadMonitor.GetByHours(24);

            if (points.Count == 0) return;

            int maxVal = points.Max(p => p.Count);
            if (maxVal == 0) maxVal = 1;

            double padLeft = 40, padRight = 10, padTop = 10, padBottom = 5;
            double chartW = w - padLeft - padRight;
            double chartH = h - padTop - padBottom;
            double barW = chartW / points.Count;

            // Сетка Y
            for (int i = 0; i <= 4; i++)
            {
                double y = padTop + chartH - (chartH * i / 4.0);
                var line = new Line
                {
                    X1 = padLeft, Y1 = y, X2 = w - padRight, Y2 = y,
                    Stroke = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                    StrokeThickness = 1
                };
                ChartCanvas.Children.Add(line);

                var label = new TextBlock
                {
                    Text = (maxVal * i / 4).ToString(),
                    Foreground = new SolidColorBrush(Color.FromRgb(125, 133, 144)),
                    FontSize = 10
                };
                Canvas.SetLeft(label, 0);
                Canvas.SetTop(label, y - 8);
                ChartCanvas.Children.Add(label);
            }

            // Столбцы
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                double barH = (double)p.Count / maxVal * chartH;
                double x = padLeft + i * barW;
                double y = padTop + chartH - barH;

                byte alpha = (byte)(80 + (int)(175.0 * p.Count / maxVal));
                var rect = new Rectangle
                {
                    Width = Math.Max(barW - 2, 1),
                    Height = Math.Max(barH, 1),
                    Fill = new SolidColorBrush(Color.FromArgb(alpha, 31, 111, 235)),
                    RadiusX = 2,
                    RadiusY = 2
                };
                Canvas.SetLeft(rect, x + 1);
                Canvas.SetTop(rect, y);
                ChartCanvas.Children.Add(rect);

                // Значение над баром
                if (p.Count > 0 && barW > 20)
                {
                    var val = new TextBlock
                    {
                        Text = p.Count.ToString(),
                        Foreground = new SolidColorBrush(Color.FromRgb(230, 237, 243)),
                        FontSize = 10,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    Canvas.SetLeft(val, x + barW / 2 - 8);
                    Canvas.SetTop(val, y - 16);
                    ChartCanvas.Children.Add(val);
                }
            }

            // Подписи оси X (каждый N-й)
            int step = Math.Max(1, points.Count / 12);
            for (int i = 0; i < points.Count; i += step)
            {
                var p = points[i];
                double x = padLeft + i * barW + barW / 2;
                var lbl = new TextBlock
                {
                    Text = p.Label,
                    Foreground = new SolidColorBrush(Color.FromRgb(125, 133, 144)),
                    FontSize = 10
                };
                Canvas.SetLeft(lbl, x - 14);
                Canvas.SetTop(lbl, 2);
                XAxisCanvas.Children.Add(lbl);
            }
        }

        private void ChartMode_CheckedMinute(object sender, RoutedEventArgs e)
        {
            _chartByMinutes = true;
            DrawChart();
        }

        private void ChartMode_CheckedHour(object sender, RoutedEventArgs e)
        {
            _chartByMinutes = false;
            DrawChart();
        }

        // ─── Системный лог ────────────────────────────────────────────────────

        private void AppendSystemLog(string msg)
        {
            SystemLogBox.AppendText($"{msg}\n");
            SystemLogBox.ScrollToEnd();
        }

        private void ClearSystemLog_Click(object sender, RoutedEventArgs e) => SystemLogBox.Clear();

        private void SaveSystemLog_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"syslog_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, SystemLogBox.Text);
                AppendSystemLog($"💾 Системный лог сохранён: {dlg.FileName}");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _server.Stop();
            _uiTimer.Stop();
            base.OnClosed(e);
        }
    }
}
