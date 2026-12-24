namespace ConsoleMode.Features.Display.Models;

public sealed class DisplayModeOption
{
    public required uint Width { get; init; }
    public required uint Height { get; init; }
    public required uint RefreshHz { get; init; }

    public string ResolutionText => $"{Width} × {Height}";
    public string RefreshText => $"{RefreshHz} Hz";

    public override string ToString() => ResolutionText;
}
