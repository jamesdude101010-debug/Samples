#!/usr/bin/env python3
"""
Static WPF check that runs on any OS (no Windows needed):
  1. every XAML file is well-formed XML;
  2. every event attribute (Click="Foo", SelectionChanged="Bar", ...) has a matching method in the code-behind;
  3. every {StaticResource Key} / {DynamicResource Key} resolves to a key defined in Theme.xaml or the same file;
  4. every x:Name is unique per file;
  5. generates the partial-class stubs that the XAML compiler would generate, so the C# can be compiled against the real WPF
     reference assemblies (see tools/check_wpf.sh).
This is NOT a substitute for running the app: it cannot see layout, templates or binding errors.
"""
import re, sys, os, glob, xml.etree.ElementTree as ET

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'SwiftFetch.App')
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wpfcheck', 'obj', 'generated')
os.makedirs(OUT, exist_ok=True)
X = '{http://schemas.microsoft.com/winfx/2006/xaml}'
PRES = '{http://schemas.microsoft.com/winfx/2006/xaml/presentation}'
EVENTS = {'Click','SelectionChanged','SelectedItemChanged','MouseDoubleClick','Checked','Unchecked','TextChanged','SizeChanged','PasswordChanged',
          'Loaded','Closing','Closed','MouseDown','MouseUp','KeyDown','KeyUp','Drop','SubmenuOpened','Opened','Unloaded','GotFocus','LostFocus','PreviewKeyDown'}
errors = []

def keys_in(path):
    ks = set()
    for m in re.finditer(r'x:Key="([^"{]+)"', open(path, encoding='utf-8').read()): ks.add(m.group(1))
    return ks

theme_keys = keys_in(os.path.join(ROOT, 'Theme.xaml'))
stubs = []
for xaml in sorted(glob.glob(os.path.join(ROOT, '**', '*.xaml'), recursive=True)):
    rel = os.path.relpath(xaml, ROOT)
    text = open(xaml, encoding='utf-8').read()
    try: tree = ET.parse(xaml)
    except ET.ParseError as e: errors.append(f'{rel}: XML error {e}'); continue
    root = tree.getroot()
    cls = root.attrib.get(X + 'Class')
    local_keys = keys_in(xaml)
    for m in re.finditer(r'\{(?:StaticResource|DynamicResource)\s+([^\s}]+)\}', text):
        k = m.group(1)
        if k not in theme_keys and k not in local_keys and not k.startswith('x:'):
            errors.append(f'{rel}: resource "{k}" is not defined')
    names = {}
    for el in root.iter():
        n = el.attrib.get(X + 'Name') or el.attrib.get('Name')
        if n:
            if n in names: errors.append(f'{rel}: duplicate x:Name "{n}"')
            tag = el.tag.split('}')[-1]
            names[n] = (tag, el.tag.startswith(PRES))
        for a, v in el.attrib.items():
            if a in EVENTS and not v.startswith('{'):
                names.setdefault('__handlers__', ({}, False))[0][v] = a
    if not cls: continue
    handlers = names.pop('__handlers__', ({}, False))[0]
    cs = os.path.join(ROOT, rel.replace('.xaml', '.xaml.cs'))
    code = open(cs, encoding='utf-8').read() if os.path.exists(cs) else ''
    for h in handlers:
        if not re.search(r'\b' + re.escape(h) + r'\s*\(', code): errors.append(f'{rel}: handler "{h}" ({handlers[h]}) not found in code-behind')
    ns, _, cname = cls.rpartition('.')
    base = {'Window': 'System.Windows.Window', 'Application': 'System.Windows.Application'}.get(root.tag.split('}')[-1], 'System.Windows.Window')
    fields = []
    for n, (tag, ok) in names.items():
        fields.append(f'    internal global::System.Windows.Controls.{tag} {n};' if tag not in ('GridView',) else f'    internal global::System.Windows.Controls.GridView {n};')
    fix = {'Button':'Controls','TextBlock':'Controls','TextBox':'Controls','CheckBox':'Controls','ComboBox':'Controls','ListView':'Controls','TreeView':'Controls','Menu':'Controls',
           'StackPanel':'Controls','Border':'Controls','Canvas':'Controls','ProgressBar':'Controls','TabControl':'Controls','PasswordBox':'Controls','DockPanel':'Controls',
           'Grid':'Controls','ScrollViewer':'Controls','StatusBar':'Controls.Primitives','GridSplitter':'Controls','ColumnDefinition':'Controls','GridView':'Controls','ComboBoxItem':'Controls'}
    fields = [f'    internal global::System.Windows.{fix.get(tag,"Controls")}.{tag} {n};' for n, (tag, ok) in names.items()]
    partial = 'partial class ' + cname + (' : ' + base if base and root.tag.endswith('Application') else '')
    stubs.append((cname, f'namespace {ns}\n{{\n  public {"partial class " + cname}\n  {{\n' + '\n'.join(fields) + '\n    public void InitializeComponent() { }\n  }\n}\n'))
for cname, src in stubs:
    open(os.path.join(OUT, cname + '.g.cs'), 'w').write(src)
if errors:
    print('XAML CHECK FAILED'); [print('  ' + e) for e in errors]; sys.exit(1)
print(f'XAML check OK: {len(stubs)} classes, theme keys: {len(theme_keys)}')
