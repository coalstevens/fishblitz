/// <summary>Stove presentation/interaction; fuel lifetime belongs to its nested live saved StateData.</summary>
public class WoodStove : FireWorldObject
{
    public override string PrefabId => "WoodStove";
    protected override bool HasFuelDisplay => true;
    protected override bool HasColdMessage => true;
}
