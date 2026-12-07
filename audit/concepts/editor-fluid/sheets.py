from PIL import Image
for w,h in ((2560,1392),(1920,1032)):
    for c in 'AC':
        s=Image.new('RGB',(5*690,2*h))
        for t in range(10): s.paste(Image.open(f'renders/{c}{t}_{w}.png').convert('RGB'),(t%5*690,t//5*h))
        s.resize((2000,int(2000*s.height/s.width))).save(f'renders/sheet_{c}_{w}.png')
    s=Image.new('RGB',(5*(w//4),2*(h//4)))
    for t in range(10): s.paste(Image.open(f'renders/B{t}_{w}.png').convert('RGB').resize((w//4,h//4)),(t%5*(w//4),t//5*(h//4)))
    s.save(f'renders/sheet_B_{w}.png')
