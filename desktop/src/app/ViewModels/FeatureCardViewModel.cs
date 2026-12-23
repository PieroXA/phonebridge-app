namespace PhoneBridge.Desktop.ViewModels;

/// <summary>Tarjeta de una función: nombre, icono, resumen de estado y, solo en la bocina, el nivel de audio.</summary>
public sealed class FeatureCardViewModel : ViewModelBase
{
    private string _title = "";
    private string _description = "";
    private bool _showLevel;

    public FeatureCardViewModel(ToolEntry entry) => Entry = entry;

    public ToolEntry Entry { get; }
    public string IconKey => Entry.IconKey;
    public bool IsAvailable => Entry.IsAvailable;

    public string Title { get => _title; set => Set(ref _title, value); }
    public string Description { get => _description; set => Set(ref _description, value); }
    public bool ShowLevel { get => _showLevel; set => Set(ref _showLevel, value); }
}
