using CommunityToolkit.Mvvm.ComponentModel;

namespace MultiCustomRP.App.ViewModels;

/// <summary>One entry of a combo box (localized display name + stored value).</summary>
public sealed class OptionItem : ObservableObject
{
    private string _name;

    public OptionItem(int value, string name)
    {
        Value = value;
        _name = name;
    }

    public int Value { get; }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }
}
