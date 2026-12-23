using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EzTierList.Core.Models;

namespace EzTierList.App.ViewModels;

public sealed partial class TierRowViewModel : ObservableObject
{
    public TierRow Model { get; }
    public Guid Id => Model.Id;

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string ColorHex { get; set; }

    [ObservableProperty]
    public partial double LabelWidth { get; set; } = 96.0;

    public ObservableCollection<TierItemViewModel> Items { get; } = [];

    public TierRowViewModel(TierRow model, double labelWidth)
    {
        Model = model;
        Name = model.Name;
        ColorHex = model.ColorHex;
        LabelWidth = labelWidth;
    }

    partial void OnNameChanged(string value) => Model.Name = value;
    partial void OnColorHexChanged(string value) => Model.ColorHex = value;
}
