namespace ProjectSim.Ecosystem;

public static class HumanNames
{
    private static readonly string[] Names =
        ["Alva", "Astrid", "Bo", "Eira", "Elsa", "Emil", "Freja", "Hugo", "Ida", "Ivar", "Liv", "Maja", "Nils", "Olle", "Saga", "Vera"];

    public static string Select(int worldSeed, int entityId)
    {
        // Identity hashing keeps naming independent of both simulation random streams.
        var value = unchecked((uint)worldSeed ^ (uint)entityId * 0x9E3779B9u);
        value ^= value >> 16;
        value = unchecked(value * 0x7FEB352Du);
        value ^= value >> 15;
        value = unchecked(value * 0x846CA68Bu);
        value ^= value >> 16;
        return Names[value % (uint)Names.Length];
    }
}
