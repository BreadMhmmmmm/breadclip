using System.Reflection;
using InstantReplay.Tray;
using InstantReplay.Poc.Diagnostics;
internal static class LoadingRevealChecks
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic;
    static T Field<T>(object owner,string name)=>(T)owner.GetType().GetField(name,F)!.GetValue(owner)!;
    internal static async Task RunAsync(RecorderWindow owner,string evidence)
    {
        using var form=new Form{ClientSize=new(640,420),StartPosition=FormStartPosition.Manual,Location=new(60,60),ShowInTaskbar=false,TopMost=true};
        using var preview=new ClipPreview{Dock=DockStyle.Fill};form.Controls.Add(preview);form.Show(owner);
        using var poster=new Bitmap(32,18);using(var graphics=Graphics.FromImage(poster))graphics.Clear(Color.Lime);
        var path=owner.Gallery.Clips.First().Path;
        await preview.OpenAsync(path,false,poster).WaitAsync(TimeSpan.FromSeconds(15));
        var image=Field<System.Windows.Controls.Image>(preview,"_loadingPoster");var opacities=new List<double>();
        for(var i=0;i<45;i++){opacities.Add(image.Source is null?0:image.Opacity);await Task.Delay(16);}
        if(!opacities.Any(value=>value>.05&&value<.95)||image.Source is not null)throw new InvalidDataException("Decoded preview did not crossfade its poster and clear it.");
        File.WriteAllLines(Path.Combine(evidence,"poster-opacity.txt"),opacities.Select(value=>value.ToString("F4")));
        using var timeline=new WaveformTimeline{Dock=DockStyle.Fill};preview.Release();preview.Visible=false;form.Controls.Add(timeline);timeline.BringToFront();
        timeline.Loading(TimeSpan.FromSeconds(4));
        var thumb=ClipMediaAnalysis.Thumbnail(path,CancellationToken.None,160);
        timeline.SetFilmstrip([thumb]);timeline.RevealFilmstrip();
        var frames=new List<double>();
        for(var i=0;i<30;i++){frames.Add(Field<double>(timeline,"_filmOpacity"));await Task.Delay(16);}
        if(!frames.Any(value=>value>.05&&value<.95)||frames.Last()!=1)throw new InvalidDataException("Filmstrip population did not animate to completion.");
        var tiles=Field<Bitmap[]>(timeline,"_filmTiles");
        using var painted=new Bitmap(timeline.Width,timeline.Height);using(var graphics=Graphics.FromImage(painted))timeline.PaintAtSize(graphics,timeline.Size);
        if(tiles.Length==0||!ReferenceEquals(tiles,Field<Bitmap[]>(timeline,"_filmTiles")))throw new InvalidDataException("Filmstrip tiles were not reused at the same row height.");
        File.WriteAllLines(Path.Combine(evidence,"film-population.txt"),frames.Select(value=>$"opacity {value:F4}, drop offset {8*(1-value):F2}"));
        form.Close();
        Console.WriteLine("PASS decoded-preview crossfade, first filmstrip descent/fade and retained tile cache.");
    }
}
