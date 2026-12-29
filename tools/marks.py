"""Rasterize Kettu's AgentMark artwork from a local checkout for AppKit."""
from pathlib import Path
from playwright.sync_api import sync_playwright
import json, os, shutil, subprocess

repo = Path(os.environ.get('KETTU_SRC', Path.home() / 'project/Kettu'))
src = repo / 'src/renderer/src'
marks = src / 'components/agents/marks'
root = Path(__file__).resolve().parents[1]
out = root / 'assets/marks'
out.mkdir(exist_ok=True)
# Use Kettu's own renderer components, alias table, brand gradients and theme tokens.
program = """
const fs = require('node:fs'), ts = require('typescript')
const React = require('react'), {renderToStaticMarkup} = require('react-dom/server')
for (const ext of ['.ts', '.tsx']) require.extensions[ext] = (mod, file) => {
  const code = fs.readFileSync(file,'utf8').replace(
    "'@hugeicons/core-free-icons/AiProgrammingIcon'",
    JSON.stringify(process.cwd()+'/node_modules/@hugeicons/core-free-icons/dist/esm/AiProgrammingIcon.js'))
  const {outputText} = ts.transpileModule(code, {
    fileName:file,compilerOptions:{jsx:ts.JsxEmit.ReactJSX,target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS,esModuleInterop:true}
  })
  mod._compile(outputText,file)
}
const {AGENT_MARKS} = require('./src/renderer/src/components/agents/marks/index.ts')
const result = {}
for (const [key,{viewBox,Body}] of Object.entries(AGENT_MARKS)) {
  result[key] = renderToStaticMarkup(React.createElement('svg',{viewBox,width:96,height:96},
      React.createElement(Body,{mono:false})))
}
console.log(JSON.stringify(result))
"""
icons = json.loads(subprocess.check_output(['node','-e',program],cwd=repo))
tokens = (src/'styles/tokens.css').read_text()
with sync_playwright() as p:
    b = p.chromium.launch(executable_path=os.environ.get('CHROME'))
    page = b.new_page(viewport={'width':96,'height':96},color_scheme='light')
    page.route('**/*',lambda route: route.abort())
    page.set_content('<style>'+tokens+'body{margin:0;color:var(--text-primary)}svg{display:block}</style>')
    for key,svg in icons.items():
        for theme in ('light','dark'):
            page.evaluate('([theme,svg])=>{document.documentElement.dataset.theme=theme;document.body.innerHTML=svg}', [theme,svg])
            png = page.screenshot(omit_background=True)
            (out/f'{key}-{theme}.png').write_bytes(png)
    b.close()
shutil.copyfile(marks/'LICENSES.txt',root/'reference-notices/Kettu-AgentMarks-LICENSES.txt')
print('Rendered',len(icons),'agent marks in both themes')
