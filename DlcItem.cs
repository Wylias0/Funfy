using System.ComponentModel;        // ← ДОБАВЬ для INotifyPropertyChanged
using System.Runtime.CompilerServices; // ← ДОБАВЬ для CallerMemberName
using System.Text.Json.Serialization;

namespace App
{
    public class DlcItem : INotifyPropertyChanged
    {
        // Свойства для JSON (оставляем как есть)
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";
        
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";
        
        [JsonPropertyName("size")]
        public string Size { get; set; } = "";
        
        [JsonPropertyName("required")]
        public bool Required { get; set; }
        
        [JsonPropertyName("url")]
        public string Url { get; set; } = "";
        
        [JsonPropertyName("icon")]
        public string Icon { get; set; } = "🎮";
        
        // Свойства для UI с уведомлениями
        [JsonIgnore]
        public string DisplayText => $"{Icon} {Id} - {Name} ({Size})";
        
        private bool _isSelected;
        [JsonIgnore]
        public bool IsSelected 
        { 
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
        
        private bool _isEnabled = true;
        [JsonIgnore]
        public bool IsEnabled 
        { 
            get => _isEnabled;
            set => SetField(ref _isEnabled, value);
        }

        private bool _isDownloaded = false;
        [JsonIgnore]
        public bool IsDownloaded 
        { 
            get => _isDownloaded;
            set => SetField(ref _isDownloaded, value);
        }
        
        // Реализация INotifyPropertyChanged
        public event PropertyChangedEventHandler? PropertyChanged;
        
        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        
        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value)) 
                return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}