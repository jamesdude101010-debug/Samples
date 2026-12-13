// Developer check (Node, not needed on Windows): runs the fixture's own marker scripts against a tiny mock of getField.
// It shows each script is valid and WOULD change its marker in an engine that offers getField. It does not involve PDFium.
const fs = require('fs'), vm = require('vm');
const text = fs.readFileSync(process.argv[2], 'latin1');
const scripts = [...text.matchAll(/\/JS \(((?:\\.|[^\\)])*)\)/g)].map(m => m[1].replace(/\\([()\\])/g, '$1'));
const fields = {};
const context = vm.createContext({ getField: n => (fields[n] ??= { value: 'UNCHANGED' }) });
for (const s of scripts) vm.runInContext(s, context);
const changed = Object.values(fields).filter(f => f.value === 'EXECUTED').length;
console.log(`scripts: ${scripts.length}, markers changed under the mock: ${changed}`);
process.exit(scripts.length === 20 && changed === 20 ? 0 : 1);
