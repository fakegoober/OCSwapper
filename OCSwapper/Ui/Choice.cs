namespace OCSwapper.Ui;

/// <summary>A dropdown entry: what the player sees and the value it stands for.</summary>
internal sealed record Choice(string Label, string Key)
{
    public const string None = "";
    public static readonly Choice DontChange = new("(don't change)", None);
}
