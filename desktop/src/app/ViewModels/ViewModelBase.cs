using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PhoneBridge.Desktop.ViewModels;

/// <summary>Base mínima de INotifyPropertyChanged (sin paquetes externos).</summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Con <c>null</c> o vacío, todos los enlaces se vuelven a leer.</summary>
    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}
