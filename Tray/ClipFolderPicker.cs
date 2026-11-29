namespace InstantReplay.Tray;

internal static class ClipFolderPicker
{
    internal static FolderBrowserDialog Create(string initial)
    {
        return new FolderBrowserDialog
        {
            AutoUpgradeEnabled = true,
            Description = "Choose where Bread Clip saves new clips",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            SelectedPath = Directory.Exists(initial) ? initial : ""
        };
    }
}
