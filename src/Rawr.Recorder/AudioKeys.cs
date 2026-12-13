namespace Rawr.Recorder;

public static class AudioKeys
{
    public const string Pc = "pc";
    public const string Mic = "mic";
    public const string Discord = "discord";

    public static string Custom(int index) => $"custom:{index}";
}
