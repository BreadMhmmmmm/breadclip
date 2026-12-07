import pathlib,subprocess,tempfile
from PIL import Image
here=pathlib.Path(__file__).resolve().parent;out=here/'renders';out.mkdir(exist_ok=True)
chrome=r"C:\Program Files\Google\Chrome\Application\chrome.exe"
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as p:
    def shot(name,w,h,q):
        subprocess.run([chrome,'--headless','--disable-gpu','--no-first-run','--hide-scrollbars',f'--user-data-dir={p}',f'--window-size={w},{h}',f'--screenshot={out/name}',(here/'index.html').as_uri()+'?'+q],check=True,capture_output=True,timeout=60)
    shot('open-2560.png',2560,1392,'t=6');shot('closed-2560.png',2560,1392,'closed');shot('open-1920.png',1920,1032,'t=0');shot('small-1366.png',1366,720,'t=6')
    s=Image.new('RGB',(5*690,2*770),'#0b0c10')
    for n in range(10):
        shot(f'_t{n}.png',2560,1392,f't={n}');s.paste(Image.open(out/f'_t{n}.png').convert('RGB').crop((98,72,98+676,72+756)),(n%5*690+7,n//5*770+7));(out/f'_t{n}.png').unlink()
    s.save(out/'all-tools.png')
