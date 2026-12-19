namespace OCSwapper.Ui;

/// <summary>A dropdown entry: what the player sees and the value it stands for.</summary>
internal sealed record Choice(string Label, string Key)
{
    public const string None = "";
    public static string PresetLabel(string name, int mods) => mods == 1 ? $"{name} (1 mod)" : $"{name} ({mods} mods)";
    public static readonly Choice DontChange = new("(don't change)", None);
}
