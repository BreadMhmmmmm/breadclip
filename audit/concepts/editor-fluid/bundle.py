# Joins the prototype into one file that opens by itself.
import re
rd=lambda p:open(p,encoding='utf-8').read()
h=rd('index.html').replace('<link rel="stylesheet" href="style.css">','<style>'+rd('style.css')+'</style>')
h=re.sub(r'<script src="(\w+\.js)"></script>',lambda m:'<script>'+rd(m[1])+'</script>',h)
assert 'src="kit' not in h and 'href="style' not in h
open('BreadClip-edit-pane-concepts.html','w',encoding='utf-8',newline='\n').write(h)
