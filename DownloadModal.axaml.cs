using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;

namespace App
{
    public partial class DownloadModal : Window
    {
        private bool _allSelected = false;

        // ID инсталлятора в конфиге
        private const string InstallerId = "__Installer";

        public ObservableCollection<DlcItem> DlcItems { get; } = new();
        public string pathFolder;
        public bool RepairMode { get; }
        private static HttpClient _httpClient;
        private bool _downloadStarted = false;
        private static CancellationTokenSource _globalCancellationTokenSource;
        private static SemaphoreSlim _downloadSemaphore;

        static DownloadModal()
        {
            // Глобальные сетевые настройки
            ServicePointManager.DefaultConnectionLimit = 20;
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.UseNagleAlgorithm = false;

            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
                MaxConnectionsPerServer = 10,
                EnableMultipleHttp2Connections = true,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                ConnectTimeout = TimeSpan.FromSeconds(30),
                ResponseDrainTimeout = TimeSpan.FromSeconds(30)
            };

            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromMinutes(30),
                MaxResponseContentBufferSize = 1024 * 1024 * 100 // 100MB
            };

            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            _httpClient.DefaultRequestHeaders.Accept.ParseAdd("*/*");
            _httpClient.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br");

            _downloadSemaphore = new SemaphoreSlim(5, 5); // максимум 5 параллельных загрузок (между DLC)
            _globalCancellationTokenSource = new CancellationTokenSource();
        }

        public DownloadModal(string? folderPath = null, bool repairMode = false)
        {
            InitializeComponent();
            RepairMode = repairMode;
            pathFolder = folderPath ?? string.Empty;
            if (RepairMode)
            {
                BtnDownload.Content = "🔧 Repair";
            }
            else
            {
                BtnDownload.Content = "📥 Download";
            }

            LoadDlcFromJson();

            if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
            {
                Log($"🔍 Checking downloaded DLC in: {folderPath}");
                CheckDownloadedDlc(folderPath);
            }

            if (RepairMode)
            {
                FilterDownloadedItems();
            }

            DlcListControl.ItemsSource = DlcItems;
        }

        // Лог в MainWindow или в консоль
        private void Log(string message)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (MainWindow.Instance != null)
                {
                    MainWindow.Instance.AddLog(message);
                }
                else
                {
                    Console.WriteLine("dafualt message" + message);
                    Console.WriteLine(message);
                }
            });
        }

        private void UpdateProgress(double percentage, string? status = null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (MainWindow.Instance != null)
                {
                    MainWindow.Instance.UpdateProgress(percentage, status);
                }
                else
                {
                    Console.WriteLine($"Progress: {percentage:F1}% - {status}");
                }
            });
        }

        private void ClearLogs()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (MainWindow.Instance != null)
                {
                    MainWindow.Instance.ClearLogs();
                }
                else
                {
                    Console.Clear();
                }
            });
        }

        public void LoadDlcFromJson()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var resourceName = $"{assembly.GetName().Name}.dlc_config.json";

                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream == null)
                {
                    Log($"❌ Embedded resource '{resourceName}' not found!");

                    var allResources = assembly.GetManifestResourceNames();
                    Log("Available embedded resources:");
                    foreach (var res in allResources)
                    {
                        Log($"  - {res}");
                    }

                    LoadExternalConfig();
                    return;
                }

                using var reader = new StreamReader(stream);
                string json = reader.ReadToEnd();

                var config = JsonSerializer.Deserialize<DlcConfig>(json);

                if (config?.DlcList != null)
                {
                    DlcItems.Clear();
                    foreach (var dlc in config.DlcList)
                    {
                        var isInstaller = string.Equals(dlc.Id, InstallerId, StringComparison.OrdinalIgnoreCase);

                        DlcItems.Add(new DlcItem
                        {
                            Id = dlc.Id,
                            Name = dlc.Name,
                            Size = dlc.Size,
                            Required = dlc.Required,
                            Icon = dlc.Icon,
                            Url = dlc.Url,

                            // __installer всегда выбран
                            IsSelected = dlc.Required || isInstaller,
                            // и доступен (если хочешь запретить снятие галки — можно поменять логику IsEnabled)
                            IsEnabled = !dlc.Required || isInstaller
                        });
                    }

                    Log($"✅ Loaded {DlcItems.Count} DLC items from embedded config");
                }
            }
            catch (Exception ex)
            {
                Log($"❌ Error loading embedded config: {ex.Message}");
                LoadExternalConfig();
            }
        }

        private void LoadExternalConfig()
        {
            string fallbackPath = "dlc_config.json";

            if (File.Exists(fallbackPath))
            {
                try
                {
                    string json = File.ReadAllText(fallbackPath);
                    var config = JsonSerializer.Deserialize<DlcConfig>(json);

                    if (config?.DlcList != null)
                    {
                        DlcItems.Clear();
                        foreach (var dlc in config.DlcList)
                        {
                            var isInstaller = string.Equals(dlc.Id, InstallerId, StringComparison.OrdinalIgnoreCase);

                            DlcItems.Add(new DlcItem
                            {
                                Id = dlc.Id,
                                Name = dlc.Name,
                                Size = dlc.Size,
                                Required = dlc.Required,
                                Icon = dlc.Icon,
                                Url = dlc.Url,
                                IsSelected = dlc.Required || isInstaller,
                                IsEnabled = !dlc.Required || isInstaller
                            });
                        }

                        Log($"✅ Loaded {DlcItems.Count} DLC items from external config");
                    }
                }
                catch (Exception ex)
                {
                    Log($"❌ Error loading external config: {ex.Message}");
                }
            }
            else
            {
                Log("⚠️ External config file also not found");
            }
        }

        private async void DownloadSelected_Click(object sender, RoutedEventArgs e)
        {
            var selected = DlcItems.Where(d => d.IsSelected).ToList();
            List<DlcItem> toDownload;

            if (RepairMode)
            {
                toDownload = selected;
                Log($"🔧 Repair Mode: Preparing to repair {selected.Count} DLC items");
            }
            else
            {
                // __installer всегда скачивается, даже если уже IsDownloaded
                toDownload = selected
                    .Where(d => !d.IsDownloaded || d.Id == InstallerId)
                    .ToList();

                Log($"⬇️ Download Mode: Preparing to download {toDownload.Count} new DLC items");
            }

            if (toDownload.Count == 0)
            {
                ShowMessage("No selection", "Please select at least one DLC");
                return;
            }

            // 🔹 Блокируем кнопки в MainWindow
            MainWindow.Instance?.SetMainButtonsEnabled(false);

            // Отключаем кнопку в самой модалке (на всякий случай)
            if (sender is Button button)
            {
                button.IsEnabled = false;
                button.Content = "Starting...";
            }

            _downloadStarted = true;
            var itemsToDownload = toDownload;
            var folderPath = this.pathFolder;

            var downloadCancellationTokenSource = new CancellationTokenSource();
            var downloadCancellationToken = downloadCancellationTokenSource.Token;

            // Закрываем окно
            Close(true);

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(100, downloadCancellationToken); // дать окну закрыться

            ClearLogs();
                    UpdateProgress(0, "Starting ultra-fast download...");
                    Log($"🚀 ULTRA-FAST MODE: {itemsToDownload.Count} items");

                    var startTime = DateTime.Now;

                    await UltraFastParallelDownload(itemsToDownload, folderPath, downloadCancellationToken);

                    var totalTime = DateTime.Now - startTime;
                    UpdateProgress(100, "Completed");
                    Log($"🏁 All downloads completed in {totalTime.TotalSeconds:F1} seconds!");
                    Log($"⚡ Average speed: {CalculateAverageSpeed(itemsToDownload, totalTime)}");
                }
                catch (OperationCanceledException)
                {
                    Log("⏹️ Download cancelled");
                    UpdateProgress(0, "Cancelled");
                }
                catch (Exception ex)
                {
                    Log($"❌ Error: {ex.Message}");
                    UpdateProgress(0, "Error");
                }
                finally
                {
                    downloadCancellationTokenSource.Dispose();

            // 🔹 Возвращаем кнопки в рабочее состояние (с UI-потока)
            Dispatcher.UIThread.Post(() =>
                    {
                        MainWindow.Instance?.SetMainButtonsEnabled(true);
                    });
                }
            }, downloadCancellationToken);
        }

        private async Task UltraFastParallelDownload(List<DlcItem> items, string downloadFolder, CancellationToken cancellationToken)
        {
            string tempFolderPath = Path.Combine(downloadFolder, "TEMPFUNNY");
            Directory.CreateDirectory(tempFolderPath);

            int totalItems = items.Count;
            int completedItems = 0;
            long totalBytesDownloaded = 0;
            var downloadStartTime = DateTime.Now;

            Log($"📥 Sequential download mode: {totalItems} item(s)");

            foreach (var item in items)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                Log($"⬇️ Starting download: {item.Name} ({item.Id})");

                DownloadResult result;
                try
                {
                    result = await DownloadSingleItemUltraFast(item, downloadFolder, tempFolderPath, cancellationToken);
                }
                catch (Exception ex)
                {
                    Log($"❌ {item.Name}: {ex.Message}");
                    continue;
                }

                if (result.Success)
                {
                    completedItems++;
                    totalBytesDownloaded += result.BytesDownloaded;

                    double progress = (double)completedItems / totalItems * 100;
                    var elapsed = DateTime.Now - downloadStartTime;
                    var currentSpeed = elapsed.TotalSeconds > 0
                        ? totalBytesDownloaded / elapsed.TotalSeconds
                        : 0;

                    UpdateProgress(progress, $"{completedItems}/{totalItems}");

                    var name = result.Item?.Name ?? item.Name ?? "Unknown";
                    Log($"✅ {completedItems}/{totalItems}: {name} - {FormatBytes(result.BytesDownloaded)}");
                }
                else
                {
                    Log($"❌ Failed: {item.Name}");
                }
            }

            // Чистим временную папку
            try
            {
                if (Directory.Exists(tempFolderPath))
                {
                    Directory.Delete(tempFolderPath, true);
                    Log("🧹 Temp folder cleaned");
                }
            }
            catch (Exception ex)
            {
                Log($"⚠️ Failed to delete temp folder: {ex.Message}");
            }

            Log($"\n📊 Download Summary:");
            Log($"   Total items: {totalItems}");
            Log($"   Successful: {completedItems}");
            Log($"   Total downloaded: {FormatBytes(totalBytesDownloaded)}");
            Log($"   Total time: {(DateTime.Now - downloadStartTime).TotalSeconds:F1}s");
        }

        private async Task<DownloadResult> DownloadSingleItemUltraFast(DlcItem item, string downloadFolder, string tempFolder, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(item.Url))
                return new DownloadResult { Success = false, Item = item };

            var zipFilePath = Path.Combine(tempFolder, $"{item.Id}.zip");
            var extractFolder = Path.Combine(downloadFolder, item.Id);

            try
            {
                await _downloadSemaphore.WaitAsync(cancellationToken);

                var downloadResult = await DownloadWithMaximumSpeed(item.Url, zipFilePath, item.Name, cancellationToken);
                if (!downloadResult.Success)
                    return downloadResult;

                if (Directory.Exists(extractFolder))
                {
                    Directory.Delete(extractFolder, true);
                }
                Directory.CreateDirectory(extractFolder);

                // Распаковка через SharpCompress
                await ExtractArchiveAsync(zipFilePath, extractFolder, cancellationToken);

                File.Delete(zipFilePath);

                return downloadResult;
            }
            catch (Exception ex)
            {
                Log($"   ❌ {item.Name}: {ex.Message}");
                return new DownloadResult { Success = false, Item = item };
            }
            finally
            {
                _downloadSemaphore.Release();
            }
        }

        private async Task<DownloadResult> DownloadWithMaximumSpeed(string url, string filePath, string fileName, CancellationToken cancellationToken)
        {
            var startTime = DateTime.Now;
            long totalBytes = 0;

            try
            {
                using (var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                {
                    response.EnsureSuccessStatusCode();

                    totalBytes = response.Content.Headers.ContentLength ?? -1L;

                    using (var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken))
                    using (var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024, useAsync: true))
                    {
                        var buffer = new byte[1024 * 1024 * 2];
                        long totalBytesRead = 0;
                        var lastReportTime = DateTime.Now;
                        var lastBytesRead = 0L;

                        while (true)
                        {
                            if (cancellationToken.IsCancellationRequested)
                                break;

                            int bytesRead = await contentStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                            if (bytesRead == 0) break;

                            await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                            totalBytesRead += bytesRead;

                            var now = DateTime.Now;
                            if ((now - lastReportTime).TotalSeconds >= 1.0)
                            {
                                var timeDiff = (now - lastReportTime).TotalSeconds;
                                var bytesDiff = totalBytesRead - lastBytesRead;
                                var currentSpeed = bytesDiff / Math.Max(timeDiff, 0.1);

                                if (totalBytes > 0)
                                {
                                    double progress = (double)totalBytesRead / totalBytes * 100;
                                    Log($"   ⚡ {fileName}: {progress:F1}% ({FormatSpeed(currentSpeed)})");
                                }

                                lastReportTime = now;
                                lastBytesRead = totalBytesRead;
                            }
                        }
                    }

                    var downloadTime = DateTime.Now - startTime;
                    var downloadSpeed = totalBytes > 0 && downloadTime.TotalSeconds > 0
                        ? totalBytes / downloadTime.TotalSeconds
                        : 0;

                    Log($"   ✅ {fileName}: {FormatSpeed(downloadSpeed)} - {downloadTime.TotalSeconds:F1}s");

                    return new DownloadResult
                    {
                        Success = true,
                        BytesDownloaded = totalBytes,
                        Speed = downloadSpeed,
                        DownloadTime = downloadTime,
                        Item = new DlcItem { Name = fileName }
                    };
                }
            }
            catch (Exception ex)
            {
                Log($"   ❌ Failed: {fileName} - {ex.Message}");
                return new DownloadResult { Success = false, Item = new DlcItem { Name = fileName } };
            }
        }

        private async Task ExtractArchiveAsync(string zipFilePath, string extractFolder, CancellationToken cancellationToken)
        {
            // На всякий случай убеждаемся, что папка есть
            Directory.CreateDirectory(extractFolder);

            // Имя DLC = последний сегмент пути (например "__Installer")
            var trimmed = extractFolder.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar
            );
            var dlcId = Path.GetFileName(trimmed);

            using var archive = ZipArchive.Open(zipFilePath);

            var entries = archive.Entries
                .Where(e => !e.IsDirectory)
                .ToList();

            Log($"📦 Extracting {entries.Count} files from archive: {Path.GetFileName(zipFilePath)}");

            foreach (var entry in entries)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                try
                {
                    // Нормализуем путь внутри архива
                    var parts = entry.Key
                        .Replace('\\', '/')
                        .Split('/', StringSplitOptions.RemoveEmptyEntries)
                        .ToList();

                    if (parts.Count == 0)
                        continue;

                    // 🔹 Если первый сегмент совпадает с именем папки (__Installer),
                    //    убираем его, чтобы не было __Installer\__Installer\...
                    if (!string.IsNullOrEmpty(dlcId) &&
                        parts[0].Equals(dlcId, StringComparison.OrdinalIgnoreCase))
                    {
                        parts.RemoveAt(0);
                    }

                    // Если после среза получить нечего — пропускаем
                    if (parts.Count == 0)
                        continue;

                    var relativePath = string.Join(Path.DirectorySeparatorChar, parts);
                    var destinationPath = Path.Combine(extractFolder, relativePath);

                    var dir = Path.GetDirectoryName(destinationPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    // 🔹 Если уже есть файл/папка с таким именем — удаляем
                    if (File.Exists(destinationPath))
                    {
                        try
                        {
                            File.Delete(destinationPath);
                        }
                        catch (Exception exDel)
                        {
                            Log($"⚠️ Failed to delete existing file '{destinationPath}': {exDel.Message}");
                        }
                    }
                    else if (Directory.Exists(destinationPath))
                    {
                        try
                        {
                            Directory.Delete(destinationPath, recursive: true);
                        }
                        catch (Exception exDel)
                        {
                            Log($"⚠️ Failed to delete existing directory '{destinationPath}': {exDel.Message}");
                        }
                    }

                    // Пишем новый файл
                    using var entryStream = entry.OpenEntryStream();
                    using var fileStream = new FileStream(
                        destinationPath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None,
                        bufferSize: 81920,
                        useAsync: true);

                    await entryStream.CopyToAsync(fileStream, 81920, cancellationToken);
                }
                catch (Exception ex)
                {
                    Log($"   ⚠️ Extract error: {entry.Key} - {ex.Message}");
                }
            }
        }


        private string CalculateAverageSpeed(List<DlcItem> items, TimeSpan totalTime)
        {
            long estimatedTotalSize = 0;
            foreach (var item in items)
            {
                if (!string.IsNullOrEmpty(item.Size))
                {
                    if (item.Size.Contains("MB", StringComparison.OrdinalIgnoreCase))
                    {
                        if (double.TryParse(item.Size.Replace("MB", "").Trim(), out double mb))
                            estimatedTotalSize += (long)(mb * 1024 * 1024);
                    }
                    else if (item.Size.Contains("GB", StringComparison.OrdinalIgnoreCase))
                    {
                        if (double.TryParse(item.Size.Replace("GB", "").Trim(), out double gb))
                            estimatedTotalSize += (long)(gb * 1024 * 1024 * 1024);
                    }
                }
            }

            if (estimatedTotalSize > 0 && totalTime.TotalSeconds > 0)
            {
                var avgSpeed = estimatedTotalSize / totalTime.TotalSeconds;
                return FormatSpeed(avgSpeed);
            }

            return "unknown";
        }

        private string FormatSpeed(double bytesPerSecond)
        {
            if (bytesPerSecond >= 1024 * 1024 * 1024)
                return $"{(bytesPerSecond / (1024 * 1024 * 1024)):F2} GB/s";
            if (bytesPerSecond >= 1024 * 1024)
                return $"{(bytesPerSecond / (1024 * 1024)):F1} MB/s";
            if (bytesPerSecond >= 1024)
                return $"{(bytesPerSecond / 1024):F0} KB/s";

            return $"{bytesPerSecond:F0} B/s";
        }

        private string FormatBytes(long bytes)
        {
            if (bytes >= 1024 * 1024 * 1024)
                return $"{(bytes / (1024.0 * 1024.0 * 1024.0)):F2} GB";
            if (bytes >= 1024 * 1024)
                return $"{(bytes / (1024.0 * 1024.0)):F1} MB";
            if (bytes >= 1024)
                return $"{(bytes / 1024.0):F0} KB";

            return $"{bytes} B";
        }

        public void CheckDownloadedDlc(string downloadFolder)
        {
            if (!Directory.Exists(downloadFolder))
            {
                ShowMessage("Not found", $"Download folder not found: {downloadFolder}");
                return;
            }

            var downloadedFiles = Directory.GetDirectories(downloadFolder)
                .Select(Path.GetFileName)
                .Where(f => f != null)
                .Select(f => f!)
                .ToList();

            Log($"🔍 Found {downloadedFiles.Count} folders in {downloadFolder}");

            foreach (var dlc in DlcItems)
            {
                string expectedFolderName = dlc.Id;
                dlc.IsDownloaded = downloadedFiles.Any(folder => folder == expectedFolderName);

                if (dlc.IsDownloaded)
                {
                    Log($"✅ {dlc.Name} already downloaded");

                    dlc.IsSelected = true;
                    dlc.IsEnabled = false;

                    if (dlc.Required)
                    {
                        dlc.IsSelected = true;
                        dlc.IsEnabled = false;
                    }
                }
                else
                {
                    if (dlc.Required)
                    {
                        dlc.IsSelected = true;
                        dlc.IsEnabled = false;
                    }
                    else
                    {
                        dlc.IsSelected = false;
                        dlc.IsEnabled = true;
                    }
                }
            }
        }

        private void FilterDownloadedItems()
        {
            var downloaded = DlcItems.Where(d => d.IsDownloaded).ToList();

            Log($"🔧 Repair Mode: Showing only {downloaded.Count} downloaded DLCs");

            DlcItems.Clear();

            foreach (var dlc in downloaded)
            {
                bool isInstaller = string.Equals(dlc.Id, InstallerId, StringComparison.OrdinalIgnoreCase);

                if (isInstaller)
                {
                    // Инсталлятор: всегда выбран и нельзя снять галочку
                    dlc.IsSelected = true;
                    dlc.IsEnabled = false;
                }
                else
                {
                    dlc.IsSelected = false;
                    dlc.IsEnabled = true;
                }

                DlcItems.Add(dlc);
            }
        }

        private void ShowMessage(string title, string message)
        {
            var dialog = new Window
            {
                Title = title,
                Width = 300,
                Height = 150
            };

            var button = new Button { Content = "OK", Width = 60 };
            button.Click += (s, e) => dialog.Close();

            dialog.Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = message, Margin = new Thickness(20) },
                    button
                }
            };

            dialog.ShowDialog(this);
        }

        private void SelectAll(object? sender, RoutedEventArgs e)
        {
            _allSelected = !_allSelected;

            foreach (var item in DlcItems)
            {
                if (item.IsEnabled)
                    item.IsSelected = _allSelected;
            }

            if (sender is Button btn)
                btn.Content = _allSelected ? "Unselect all" : "Select all";
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _globalCancellationTokenSource?.Cancel();
            Log("❌ Download cancelled by user");
            Close(false);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);

            if (!_downloadStarted)
            {
                UpdateProgress(0, "Ready");
            }
        }

        private class DownloadResult
        {
            public bool Success { get; set; }
            public DlcItem? Item { get; set; }
            public long BytesDownloaded { get; set; }
            public double Speed { get; set; }
            public TimeSpan DownloadTime { get; set; }
        }
    }
}
