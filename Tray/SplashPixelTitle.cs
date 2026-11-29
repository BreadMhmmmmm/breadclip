namespace InstantReplay.Tray;

// Original five-by-seven lettering: square pixels match the mascot artwork.
internal static class SplashPixelTitle
{
    private static readonly Dictionary<char,string[]> Glyphs=new()
    {
        ['A']=["01110","10001","10001","11111","10001","10001","10001"],
        ['B']=["11110","10001","10001","11110","10001","10001","11110"],
        ['P']=["11110","10001","10001","11110","10000","10000","10000"],
        ['r']=["00000","00000","10110","11001","10000","10000","10000"],
        ['e']=["00000","00000","01110","10001","11111","10000","01110"],
        ['a']=["00000","00000","01110","00001","01111","10001","01111"],
        ['d']=["00001","00001","01101","10011","10001","10001","01111"],
        ['o']=["00000","00000","01110","10001","10001","10001","01110"],
        ['j']=["00010","00000","00110","00010","00010","10010","01100"],
        ['c']=["00000","00000","01110","10000","10000","10000","01110"],
        ['t']=["00100","00100","11111","00100","00100","00101","00010"]
    };
    internal static void Draw(Graphics graphics,string text,Color? color=null)
    {
        const int pixel=3,advance=18;var left=(LaunchArtwork.Size.Width-"A Bread Project".Length*advance)/2;
        using var ink=new SolidBrush(color??WindowTheme.Text);
        for(var i=0;i<text.Length;i++)if(Glyphs.TryGetValue(text[i],out var rows))
            for(var y=0;y<7;y++)for(var x=0;x<5;x++)if(rows[y][x]=='1')graphics.FillRectangle(ink,left+i*advance+x*pixel,361+y*pixel,pixel,pixel);
    }
}
