"""Regenerate packaged Kettu figures with local Kettu sources, Node 24 and Playwright."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import json, os, re, subprocess
root=Path(os.environ.get('KETTU_SRC', Path.home()/'project/Kettu'))/'src/renderer/src'
out=Path(__file__).resolve().parents[1]/'assets'
src=root/'features/bots/bot-figures.ts'
js='import {BOT_FIGURES} from '+json.dumps(src.as_uri())+';console.log(JSON.stringify(BOT_FIGURES))'
figs=json.loads(subprocess.check_output(['node','--input-type=module','-e',js]))
tokens=(root/'styles/tokens.css').read_text()
palette={}
for name,key,value in re.findall(r'--bot-avatar-(\w+)-(bg|fg|paper): #([\da-f]+)',tokens):
    palette.setdefault(name,{}).setdefault(key,[]).append(int(value,16))
(out/'colors.json').write_text(json.dumps(palette,indent=2))
def layer(n):
    match n:
        case {'k':'poly','tone':t,'pts':p}:return f'<polygon class="kbf-t-{t}" points="{p}"/>'
        case {'k':'line','kind':k,'d':d}:return f'<path class="kbf-s-{k}" d="{d}"/>'
        case {'k':'eyes','at':at,'r':r}:return ''.join(f'<circle cx="{x}" cy="{y}" r="{r}" fill="var(--bot-figure-ink)"/>' for x,y in at)
        case {'k':'part','name':name,'kids':kids}:return '' if name=='spout' else ''.join(map(layer,kids))
        case {'k':'drop'}:return ''
        case _:raise ValueError(n)
css=(root/'features/bots/bot-figure.css').read_text().split('/* Rig:')[0]
paints=''.join(re.findall(r'--bot-figure-[\w-]+: #[\da-f]+;',tokens))
with sync_playwright() as p:
    b=p.chromium.launch(executable_path=os.environ.get('CHROME'))
    page=b.new_page(viewport={'width':128,'height':128})
    for preset,f in figs.items():
        x,y=f['at']
        v=100/f['fit']
        svg=f'<svg viewBox="{50-x*v/100} {50-y*v/100} {v} {v}">'+''.join(map(layer,f['nodes']))+'</svg>'
        page.set_content(f'<style>:root{{{paints}}}{css}</style><div class="kbf">{svg}</div>')
        for name,color in palette.items():
            page.evaluate('c=>document.body.style.setProperty("--c",c)',f'#{color["paper"][0]:06x}')
            page.screenshot(path=out/f'{preset}-{name}.png',omit_background=True)
    b.close()
