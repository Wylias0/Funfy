using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Reflection;           // <-- для Assembly
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;          // <-- для Dispatcher


namespace App
{
    public partial class DeleteModal : Window
    {
        public ObservableCollection<DlcItem> DlcItems { get; } = new();
        private string _folderPath;

        private List<DlcItem> _allDlcItems = new();

        private const string InstallerId = "__installer"; // <-- добавили


        public DeleteModal(string folderPath)
        {
            InitializeComponent();
            _folderPath = folderPath;

            LoadDlcFromJson(); // Загружаем все DLC из JSON

            if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
            {
                Console.WriteLine($"🔍 Checking downloaded DLC in: {folderPath}");
                CheckDownloadedDlc(folderPath); // Проверяем какие скачаны
            }
            else
            {
                Console.WriteLine("⚠️ Folder not found or empty");
                ShowOnlyDownloadedDlc(); // Показываем пустой список
            }

            DlcListControl.ItemsSource = DlcItems; // Привязываем ОТФИЛЬТРОВАННУЮ коллекцию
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

                    // Если встроенного ресурса нет — пробуем внешний файл,
                    // а если и его нет, создаём тестовые данные
                    LoadExternalConfig();
                    return;
                }

                using var reader = new StreamReader(stream);
                string json = reader.ReadToEnd();

                var config = JsonSerializer.Deserialize<DlcConfig>(json);

                if (config?.DlcList != null)
                {
                    _allDlcItems.Clear();

                    foreach (var dlc in config.DlcList)
                    {
                        _allDlcItems.Add(new DlcItem
                        {
                            Id = dlc.Id,
                            Name = dlc.Name,
                            Size = dlc.Size,
                            Required = dlc.Required,
                            Icon = dlc.Icon,
                            Url = dlc.Url,
                            IsSelected = false,
                            IsEnabled = true,
                            IsDownloaded = false
                        });
                    }

                    Log($"✅ Loaded {_allDlcItems.Count} DLC items from embedded config");
                }
            }
            catch (Exception ex)
            {
                Log($"❌ Error loading embedded config: {ex.Message}");
                LoadExternalConfig();
            }
        }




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
                    Console.WriteLine(message);
                }
            });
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
                        _allDlcItems.Clear();

                        foreach (var dlc in config.DlcList)
                        {
                            _allDlcItems.Add(new DlcItem
                            {
                                Id = dlc.Id,
                                Name = dlc.Name,
                                Size = dlc.Size,
                                Required = dlc.Required,
                                Icon = dlc.Icon,
                                Url = dlc.Url,
                                IsSelected = false,
                                IsEnabled = true,
                                IsDownloaded = false
                            });
                        }

                        Log($"✅ Loaded {_allDlcItems.Count} DLC items from external config");
                    }
                    else
                    {
                        Log("⚠️ External config has no DLC list, using test data");
                        CreateTestData();
                    }
                }
                catch (Exception ex)
                {
                    Log($"❌ Error loading external config: {ex.Message}");
                    CreateTestData();
                }
            }
            else
            {
                Log("⚠️ External config file also not found, using test data");
                CreateTestData();
            }
        }


        private void CreateTestData()
        {
            _allDlcItems.Clear();

            // Тестовые данные
            _allDlcItems.Add(new DlcItem
            {
                Id = "get_famous",
                Name = "Get Famous",
                Size = "5 GB",
                Required = true,
                Icon = "🌟",
                Url = "",
                IsSelected = false,
                IsEnabled = true,
                IsDownloaded = false
            });

            _allDlcItems.Add(new DlcItem
            {
                Id = "seasons",
                Name = "Seasons",
                Size = "3 GB",
                Required = false,
                Icon = "❄️",
                Url = "",
                IsSelected = false,
                IsEnabled = true,
                IsDownloaded = false
            });

            Console.WriteLine($"✅ Created {_allDlcItems.Count} test DLC items");
        }


        public void CheckDownloadedDlc(string downloadFolder)
        {
            if (!Directory.Exists(downloadFolder))
            {
                ShowMessage("Not found", $"Download folder not found: {downloadFolder}");
                ShowOnlyDownloadedDlc(); // Показываем пустой список
                return;
            }

            // Получаем список скачанных папок
            var downloadedFolders = Directory.GetDirectories(downloadFolder)
                .Select(Path.GetFileName)
                .Where(name => name != null)
                .Select(name => name!)
                .ToList();

            Console.WriteLine($"🔍 Found {downloadedFolders.Count} downloaded folders in {downloadFolder}");

            if (downloadedFolders.Count > 0)
            {
                Console.WriteLine($"📁 Folders: {string.Join(", ", downloadedFolders)}");
            }

            // Фильтруем: оставляем только те DLC, которые есть в папке
            var downloadedDlc = _allDlcItems
                .Where(dlc => downloadedFolders.Any(folder =>
                    folder.Equals(dlc.Id, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            // Убираем installer из списка, чтобы его нельзя было удалить
            downloadedDlc = downloadedDlc
                .Where(dlc => !string.Equals(dlc.Id, InstallerId, StringComparison.OrdinalIgnoreCase))
                .ToList();

            Console.WriteLine($"📊 Found {downloadedDlc.Count} downloaded DLC items (installer hidden)");

            // Обновляем свойства для скачанных DLC
            foreach (var dlc in downloadedDlc)
            {
                dlc.IsDownloaded = true;
                dlc.IsEnabled = true; // Можно выбрать для удаления
                dlc.IsSelected = false; // По умолчанию не выбраны
            }

            // Показываем ТОЛЬКО скачанные DLC
            ShowOnlyDownloadedDlc(downloadedDlc);
        }


        private void ShowOnlyDownloadedDlc(List<DlcItem> downloadedItems = null)
        {
            if (downloadedItems == null)
            {
                downloadedItems = new List<DlcItem>();
            }

            // Очищаем коллекцию для UI
            DlcItems.Clear();

            // Добавляем только скачанные DLC
            foreach (var dlc in downloadedItems)
            {
                DlcItems.Add(dlc);
            }

            Console.WriteLine($"📋 Showing {DlcItems.Count} downloaded DLCs for deletion");

            // Обновляем привязку (на всякий случай)
            DlcListControl.ItemsSource = null;
            DlcListControl.ItemsSource = DlcItems;
        }


        private async void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            // Получаем выбранные для удаления DLC
            var selectedForDeletion = DlcItems.Where(d => d.IsSelected).ToList();

            if (selectedForDeletion.Count == 0)
            {
                ShowMessage("No selection", "Select DLC to delete");
                return;
            }

            // Подтверждение удаления
            var confirmResult = await ShowConfirmationDialog(
                "Confirm Deletion",
                $"Are you sure you want to delete {selectedForDeletion.Count} DLC(s)?\n\n" +
                string.Join("\n", selectedForDeletion.Select(d => $"• {d.Name} ({d.Id})"))
            );

            if (!confirmResult)
            {
                Console.WriteLine("🗑️ Deletion cancelled by user");
                return;
            }

            // Выполняем удаление
            await DeleteSelectedItems(selectedForDeletion);

            Close(true);
        }

        private async Task DeleteSelectedItems(List<DlcItem> items)
        {
            Console.WriteLine("🗑️ Starting deletion process...");

            int deletedCount = 0;
            int failedCount = 0;
            List<string> deletedNames = new();
            List<string> failedNames = new();

            foreach (var item in items)
            {
                try
                {
                    // Путь к папке DLC (Id соответствует имени папки)
                    string dlcFolderPath = Path.Combine(_folderPath, item.Id);

                    Console.WriteLine($"🗑️ Attempting to delete: {item.Name} (ID: {item.Id})");
                    Console.WriteLine($"   Path: {dlcFolderPath}");

                    if (Directory.Exists(dlcFolderPath))
                    {
                        // Удаляем папку рекурсивно (со всем содержимым)
                        Directory.Delete(dlcFolderPath, recursive: true);

                        // Обновляем статус в UI
                        item.IsDownloaded = false;
                        item.IsEnabled = false;
                        item.IsSelected = false;

                        deletedCount++;
                        deletedNames.Add(item.Name);
                        Console.WriteLine($"✅ Successfully deleted: {item.Name}");
                    }
                    else
                    {
                        Console.WriteLine($"⚠️ Folder not found: {dlcFolderPath}");
                        failedCount++;
                        failedNames.Add($"{item.Name} (folder not found)");
                    }
                }
                catch (UnauthorizedAccessException ex)
                {
                    Console.WriteLine($"❌ Permission error deleting {item.Name}: {ex.Message}");
                    failedCount++;
                    failedNames.Add($"{item.Name} (access denied)");
                }
                catch (IOException ex)
                {
                    Console.WriteLine($"❌ IO error deleting {item.Name}: {ex.Message}");
                    failedCount++;
                    failedNames.Add($"{item.Name} (IO error)");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Error deleting {item.Name}: {ex.Message}");
                    failedCount++;
                    failedNames.Add($"{item.Name} (error: {ex.Message})");
                }
            }

            // Удаляем удаленные элементы из списка
            RemoveDeletedItems(items);

            // Показываем результат
            string resultMessage = $"Deletion completed!\n\n" +
                                 $"✅ Successfully deleted: {deletedCount}\n" +
                                 (deletedCount > 0 ? $"   - {string.Join("\n   - ", deletedNames)}\n" : "") +
                                 $"❌ Failed: {failedCount}\n" +
                                 (failedCount > 0 ? $"   - {string.Join("\n   - ", failedNames)}\n" : "") +
                                 $"📁 Remaining DLC: {DlcItems.Count}";

            await ShowMessageDialog("Deletion Result", resultMessage);

            Console.WriteLine($"🎉 Deletion completed! Deleted: {deletedCount}, Failed: {failedCount}");
        }

        // Метод для удаления элементов из списка после удаления файлов
        private void RemoveDeletedItems(List<DlcItem> deletedItems)
        {
            // Создаем копию списка для безопасного удаления
            var itemsToRemove = deletedItems.Where(item => !item.IsDownloaded).ToList();

            foreach (var item in itemsToRemove)
            {
                DlcItems.Remove(item);
                Console.WriteLine($"📋 Removed {item.Name} from list");
            }

            // Обновляем привязку
            DlcListControl.ItemsSource = null;
            DlcListControl.ItemsSource = DlcItems;
        }

        // Метод подтверждения с диалоговым окном
        private async Task<bool> ShowConfirmationDialog(string title, string message)
        {
            var tcs = new TaskCompletionSource<bool>();

            var dialog = new Window
            {
                Title = title,
                Width = 400,
                Height = 250,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            var yesButton = new Button
            {
                Content = "Yes, Delete",
                Width = 100,
                Margin = new Thickness(5),
                Background = Brushes.Red,
                Foreground = Brushes.White
            };

            var noButton = new Button
            {
                Content = "Cancel",
                Width = 100,
                Margin = new Thickness(5)
            };

            yesButton.Click += (s, e) =>
            {
                tcs.SetResult(true);
                dialog.Close();
            };

            noButton.Click += (s, e) =>
            {
                tcs.SetResult(false);
                dialog.Close();
            };

            dialog.Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
        {
            new TextBlock
            {
                Text = message,
                Margin = new Thickness(0, 0, 0, 20),
                TextWrapping = TextWrapping.Wrap
            },
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { yesButton, noButton }
            }
        }
            };

            dialog.ShowDialog(this);
            return await tcs.Task;
        }

        // Метод для показа результата
        private async Task ShowMessageDialog(string title, string message)
        {
            var tcs = new TaskCompletionSource<bool>();

            var dialog = new Window
            {
                Title = title,
                Width = 400,
                Height = 250,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            var okButton = new Button
            {
                Content = "OK",
                Width = 80,
                Margin = new Thickness(5)
            };

            okButton.Click += (s, e) =>
            {
                tcs.SetResult(true);
                dialog.Close();
            };

            dialog.Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
        {
            new TextBlock
            {
                Text = message,
                Margin = new Thickness(0, 0, 0, 20),
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center
            },
            new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { okButton }
            }
        }
            };

            dialog.ShowDialog(this);
            await tcs.Task;
        }





        // Кнопка отмены
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Close(false);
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


    }
}



