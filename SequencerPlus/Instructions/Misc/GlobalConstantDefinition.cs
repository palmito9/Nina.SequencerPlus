using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace NINA.Plugin.SequencerPlus {

    public class GlobalConstantDefinition : INotifyPropertyChanged {

        private string _name = string.Empty;
        private string _value = string.Empty;
        private bool _isProfileSpecific;

        public string Name {
            get => _name;
            set {
                if (_name != value) {
                    _name = value;
                    RaisePropertyChanged();
                }
            }
        }

        public string Value {
            get => _value;
            set {
                if (_value != value) {
                    _value = value;
                    RaisePropertyChanged();
                }
            }
        }

        public bool IsProfileSpecific {
            get => _isProfileSpecific;
            set {
                if (_isProfileSpecific != value) {
                    _isProfileSpecific = value;
                    RaisePropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void RaisePropertyChanged([CallerMemberName] string propertyName = null) {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
