using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace NINA.Plugin.SequencerPlus {

    public class ProfileVariable : INotifyPropertyChanged {

        private static readonly Regex ValidNameRegex = new Regex("^[a-zA-Z_][a-zA-Z0-9_]*$", RegexOptions.Compiled);

        private string _name = string.Empty;
        private string _value = string.Empty;

        public string Name {
            get { return _name; }
            set {
                if (_name != value) {
                    _name = value;
                    RaisePropertyChanged("Name");
                    RaisePropertyChanged("IsValid");
                }
            }
        }

        public string Value {
            get { return _value; }
            set {
                if (_value != value) {
                    _value = value;
                    RaisePropertyChanged("Value");
                }
            }
        }

        public bool IsValid {
            get {
                return !string.IsNullOrWhiteSpace(Name) && ValidNameRegex.IsMatch(Name);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void RaisePropertyChanged([CallerMemberName] string propertyName = null) {
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
