using System.ComponentModel;
using System.Collections.Generic;

namespace App
{
    public class DlcItemViewModel : INotifyPropertyChanged
    {
        private string _id = "";
        private string _name = "";
        private string _size = "";
        private bool _isRequired;
        private string _icon = "🎮";
        private string _url = "";
        private bool _isSelected;
        private bool _isEnabled = true;
        
        public string Id
        {
            get => _id;
            set => SetField(ref _id, value);
        }
        
        public string Name
        {
            get => _name;
            set => SetField(ref _name, value);
        }
        
        public string Size
        {
            get => _size;
            set => SetField(ref _size, value);
        }
        
        public bool IsRequired
        {
            get => _isRequired;
            set => SetField(ref _isRequired, value);
        }
        
        public string Icon
        {
            get => _icon;
            set => SetField(ref _icon, value);
        }
        
        public string Url
        {
            get => _url;
            set => SetField(ref _url, value);
        }
        
        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
        
        public bool IsEnabled
        {
            get => _isEnabled;
            set => SetField(ref _isEnabled, value);
        }
        
        // Свойство для отображения в CheckBox.Content
        public string DisplayName => $"{Icon} {Id} - {Name} ({Size})";
        
        public event PropertyChangedEventHandler? PropertyChanged;
        
        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
        
        protected bool SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string propertyName = "")
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}