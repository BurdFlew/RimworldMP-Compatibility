public sealed class LayerViewState { }

public sealed class LayerViews : GamePack<LayerViewState>
{
    public override void OnLoad()
    {
        Services.Compat.LocalMethod("AsAboveSoBelow.ABBandView", "JumpTo");
        Services.Compat.LocalField("AsAboveSoBelow.ABBandMap", "viewBand");
    }
}
