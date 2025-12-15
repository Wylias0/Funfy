using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using System.ComponentModel;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using System.Linq;
using Avalonia.Threading;
using System.Text;
using System.Diagnostics;

namespace App
{
    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private DateTime _lastConsoleClear = DateTime.Now;

        // 🔹 Лимит строк в консоли
        private const int MaxLogLines = 30;

        // 🔹 Строки, которые реально отображаются в UI
        private readonly Queue<string> _logLines = new();

        // 🔹 Новые строки, которые ждут отрисовки
        private readonly Queue<string> _pendingLines = new();

        // 🔹 Флаг: уже запланировано обновление UI или нет
        private bool _logUpdateScheduled = false;
        public static MainWindow? Instance { get; private set; }
        public event PropertyChangedEventHandler? PropertyChanged;

        public string? path = null;
        private bool _hasSelectedFolder = false;
        private double _lastProgressWidth = 0;

        public bool HasSelectedFolder
        {
            get => _hasSelectedFolder;
            set
            {
                _hasSelectedFolder = value;
                OnPropertyChangedH(nameof(HasSelectedFolder));
            }
        }

        public MainWindow()
        {
            InitializeComponent();
            Instance = this; // Сохраняем ссылку на текущий экземпляр

            // Подписываемся на событие рендеринга
            this.AttachedToVisualTree += (s, e) =>
            {
                // После того как окно отрисовано, обновляем прогресс
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateProgress(0, "Ready");
                }, DispatcherPriority.Loaded);
            };

            // Инициализируем консоль
            ClearLogs();
            AddLog("🚀 Application started");
            AddLog("📁 Select a folder to begin");
        }

        #region Console Methods
        // Метод для добавления сообщений в консоль
        public void AddLog(string message)
        {
            var timestamp = DateTime.Now.ToString("HH:mm:ss");
            var line = $"[{timestamp}] {message}";

            lock (_pendingLines)
            {
                _pendingLines.Enqueue(line);

                // если обновление уже запланировано — второе не нужно
                if (_logUpdateScheduled)
                    return;

                _logUpdateScheduled = true;

                Dispatcher.UIThread.Post(ProcessLogQueue);
            }
        }


        private void ContactButton_Click(object? sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://funfypack.org",
                UseShellExecute = true
            });
        }



        private void ProcessLogQueue()
        {
            List<string> newLines = new();

            // забираем накопленные строки пачкой
            lock (_pendingLines)
            {
                while (_pendingLines.Count > 0)
                    newLines.Add(_pendingLines.Dequeue());

                _logUpdateScheduled = false;
            }

            // обновляем основной буфер логов
            foreach (var l in newLines)
            {
                _logLines.Enqueue(l);
                while (_logLines.Count > MaxLogLines)
                    _logLines.Dequeue();
            }

            if (ConsoleOutput is null || ConsoleScrollViewer is null)
                return;

            ConsoleOutput.Text = string.Join(Environment.NewLine, _logLines);

            // автоскролл
            ConsoleScrollViewer.ScrollToEnd();
        }



        // Метод для очистки консоли
        public void ClearLogs()
        {
            Dispatcher.UIThread.Post(() =>
            {
                ConsoleOutput.Text = string.Empty;
                UpdateProgress(0, "Ready");
            });
        }

        // Метод для обновления прогресс-бара
        public void UpdateProgress(double percentage, string status = null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    // Ограничиваем процент от 0 до 100
                    percentage = Math.Max(0, Math.Min(100, percentage));

                    // Для отладки (можно убрать после тестирования)
                    Console.WriteLine($"DEBUG UpdateProgress: {percentage:F1}% - {status}");

                    // Обновляем текст
                    if (!string.IsNullOrEmpty(status))
                    {
                        ProgressText.Text = status;
                    }
                    else
                    {
                        ProgressText.Text = $"{percentage:F1}%";
                    }

                    // Обновляем ширину прогресс-бара
                    if (ProgressBarContainer != null && ProgressBarFill != null)
                    {
                        // Ждем пока UI будет готов
                        if (ProgressBarContainer.Bounds.Width <= 10 || double.IsNaN(ProgressBarContainer.Bounds.Width))
                        {
                            // Если ширина еще не определена, планируем обновление позже
                            Dispatcher.UIThread.Post(() =>
                            {
                                UpdateProgress(percentage, status);
                            }, DispatcherPriority.Background);
                            return;
                        }

                        // Вычисляем новую ширину
                        double containerWidth = ProgressBarContainer.Bounds.Width;
                        double availableWidth = Math.Max(0, containerWidth - 10);
                        double targetWidth = availableWidth * (percentage / 100.0);

                        // Устанавливаем ширину с небольшой задержкой для плавности
                        if (Math.Abs(targetWidth - _lastProgressWidth) > 1)
                        {
                            ProgressBarFill.Width = targetWidth;
                            _lastProgressWidth = targetWidth;

                            // Принудительно обновляем UI
                            ProgressBarFill.InvalidateVisual();
                            ProgressBarContainer.InvalidateVisual();

                            Console.WriteLine($"DEBUG: ProgressBar updated to {targetWidth:F0}px ({percentage}%)");
                        }
                    }
                    else
                    {
                        Console.WriteLine("DEBUG: ProgressBar elements are null!");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"ERROR in UpdateProgress: {ex.Message}");
                }
            }, DispatcherPriority.Render); // Используем Render приоритет для обновления UI
        }



        public void SetMainButtonsEnabled(bool enabled)
        {
            // названия кнопок подставь свои (как в x:Name в XAML)
            BtnDelete.IsEnabled = enabled;
            BtnDownload.IsEnabled = enabled;
            BtnRepair.IsEnabled = enabled;
            selectBtn.IsEnabled = enabled;
            // если хочешь блокировать ещё что-то:
            // PathButton.IsEnabled  = enabled;
            // BtnDelete.IsEnabled   = enabled;
        }

        // Метод для установки статуса папки
        public void SetFolderStatus(string path, bool isSelected)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (isSelected && !string.IsNullOrEmpty(path))
                {
                    FolderStatusText.Text = $"Selected: {Path.GetFileName(path)}";
                    FolderStatusText.Foreground = Brushes.Green;
                    this.path = path;
                    _hasSelectedFolder = true;
                    AddLog($"📁 Folder selected: {path}");
                    UpdateFolderStatus(true);
                }
                else
                {
                    FolderStatusText.Text = "Folder not selected";
                    FolderStatusText.Foreground = Brushes.Red;
                    this.path = null;
                    _hasSelectedFolder = false;
                    UpdateFolderStatus(false);
                }
            });
        }
        #endregion

        #region Event Handlers
        private async void DownloadButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(this.path) || !Directory.Exists(this.path))
            {
                AddLog("❌ Error: Please select a folder first!");
                await ShowMessage("Error", "Select folder!");
                return;
            }

            // Сначала тестируем прогресс-бар


            try
            {
                // Просто открываем и закрываем окно выбора
                var modal = new DownloadModal(path);
                var result = await modal.ShowDialog<bool>(this);

                // Окно закроется сразу после нажатия Download
                // Загрузка продолжится в фоне
                if (result)
                {
                    AddLog("✅ Download started in background...");
                }
            }
            catch (Exception ex)
            {
                AddLog($"❌ Error in download process: {ex.Message}");
                UpdateProgress(0, "Error");
            }
        }

        private async void PathButton_Click(object sender, RoutedEventArgs e)
        {
            IReadOnlyList<IStorageFolder>? folder = null;

            AddLog("📁 Opening folder selector...");

            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel == null)
                {
                    AddLog("❌ Error: Cannot access file system");
                    return;
                }

                folder = await topLevel.StorageProvider.OpenFolderPickerAsync(
                    new FolderPickerOpenOptions
                    {
                        Title = "Where to save?",
                        AllowMultiple = false
                    });

                if (folder != null && folder.Count > 0 && folder[0] != null)
                {
                    var selectedFolder = folder[0];
                    string localPath = selectedFolder.Path.LocalPath;

                    this.path = localPath;
                    HasSelectedFolder = true;

                    SetFolderStatus(localPath, true);

                    AddLog("✅ Successfully selected folder");
                    AddLog($"📂 Path: {localPath}");
                    UpdateProgress(0, "Folder selected");

                    // 🔹 НОВАЯ ЛОГИКА: чистим TEMPFUNNY, если есть
                    try
                    {
                        var tempPath = System.IO.Path.Combine(localPath, "TEMPFUNNY");

                        if (System.IO.Directory.Exists(tempPath))
                        {
                            AddLog("🧹 Found temp folder 'TEMPFUNNY', deleting...");
                            System.IO.Directory.Delete(tempPath, recursive: true);
                            AddLog("✅ Temp folder 'TEMPFUNNY' removed");
                        }
                        else
                        {
                            AddLog("ℹ️ Temp folder 'TEMPFUNNY' not found – nothing to clean");
                        }
                    }
                    catch (Exception cleanupEx)
                    {
                        AddLog($"⚠️ Failed to cleanup 'TEMPFUNNY': {cleanupEx.Message}");
                    }
                }
                else
                {
                    AddLog("⚠️ Folder selection cancelled");
                }
            }
            catch (Exception ex)
            {
                AddLog($"❌ Error selecting folder: {ex.Message}");
                await ShowMessage("❌ Error", $"Failed: {ex.Message}");
            }
        }

        private async void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(this.path) || !Directory.Exists(this.path))
            {
                AddLog("❌ Error: Please select a folder first!");
                await ShowMessage("Error", "Select folder first!");
                return;
            }

            ClearLogs();
            AddLog("🗑️ Starting delete process...");
            UpdateProgress(0, "Preparing to delete...");

            try
            {
                // Используем существующий конструктор DeleteModal
                var deleteModal = new DeleteModal(path);
                var result = await deleteModal.ShowDialog<bool>(this);

                if (result)
                {
                    AddLog("✅ Deletion completed successfully");
                    UpdateProgress(100, "Deletion completed");
                }
                else
                {
                    AddLog("⚠️ Deletion cancelled");
                    UpdateProgress(0, "Cancelled");
                }
            }
            catch (Exception ex)
            {
                AddLog($"❌ Error in delete process: {ex.Message}");
                UpdateProgress(0, "Error");
            }
        }

        private async void RepairButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(path))
            {
                AddLog("❌ Error: Please select a folder first!");
                await ShowMessage("Error", "Select folder first!");
                return;
            }

            ClearLogs();
            AddLog("🔧 Starting repair process...");
            UpdateProgress(0, "Initializing repair...");

            try
            {
                // Используем существующий конструктор с repairMode
                var repairWindow = new DownloadModal(path, true);
                repairWindow.ShowDialog(this);

                // Note: В оригинальном коде нет ожидания результата
            }
            catch (Exception ex)
            {
                AddLog($"❌ Error in repair process: {ex.Message}");
                UpdateProgress(0, "Error");
            }
        }
        #endregion

        #region Helper Methods
        protected virtual void OnPropertyChangedH(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private void UpdateFolderStatus(bool hasFolder)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (hasFolder)
                {
                    FolderStatusText.Text = "Folder selected";
                    FolderStatusText.Foreground = Brushes.Green;
                }
                else
                {
                    FolderStatusText.Text = "Folder not selected";
                    FolderStatusText.Foreground = Brushes.Red;
                }
            });
        }


        private async Task ShowMessage(string title, string message)
        {
            var dialog = new Window
            {
                Title = title,
                Width = 350,
                Height = 180,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new SolidColorBrush(Color.Parse("#3c3c3c")) // 🔹 твой цвет
            };

            var textBlock = new TextBlock
            {
                Text = message,
                Margin = new Thickness(20),
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var button = new Button
            {
                Content = "OK",
                Width = 80,
                Margin = new Thickness(0, 10, 0, 20),
                HorizontalAlignment = HorizontalAlignment.Center   // 🔹 Центруем кнопку
            };

            button.Click += (s, e) => dialog.Close();

            var stackPanel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center
            };
            stackPanel.Children.Add(textBlock);
            stackPanel.Children.Add(button);

            dialog.Content = stackPanel;
            await dialog.ShowDialog(this);
        }

        // Метод для отображения детального прогресса (опционально)
        public void ShowDetailedProgress(string operation, double progress, string details)
        {
            Dispatcher.UIThread.Post(() =>
            {
                AddLog($"📊 {operation}: {progress:F1}% - {details}");
                UpdateProgress(progress, $"{operation}: {details}");
            });
        }

        // Метод для отображения ошибки в консоли
        public void LogError(string errorMessage, Exception ex = null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                AddLog($"❌ ERROR: {errorMessage}");
                if (ex != null)
                {
                    AddLog($"   📝 Details: {ex.Message}");
                }
                UpdateProgress(0, "Error occurred");
            });
        }

        // Метод для отображения успеха
        public void LogSuccess(string successMessage)
        {
            Dispatcher.UIThread.Post(() =>
            {
                AddLog($"✅ SUCCESS: {successMessage}");
                UpdateProgress(100, "Completed");
            });
        }

        // Метод для отображения предупреждения
        public void LogWarning(string warningMessage)
        {
            Dispatcher.UIThread.Post(() =>
            {
                AddLog($"⚠️ WARNING: {warningMessage}");
            });
        }

        // Публичные методы для доступа из модальных окон
        public void LogFromModal(string message)
        {
            AddLog(message);
        }

        public void UpdateProgressFromModal(double percentage, string status = null)
        {
            UpdateProgress(percentage, status);
        }

        public void ClearLogsFromModal()
        {
            ClearLogs();
        }
        #endregion
    }
}