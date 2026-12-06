import re, pickle, sys, random
src = open(sys.argv[1], encoding='utf-8').read()

# ---------- hand ports of the C# helpers (same logic) ----------
def D(x, y):
    q = abs(x) // abs(y)
    return q if (x >= 0) == (y > 0) else -q
def M(x, y):
    return x - D(x, y) * y
def Sg(v): return '-' if v < 0 else ' '
def Abs(v): return -v if v < 0 else v
def Printable(x): return chr(x) if 0x20 <= x <= 0x7E else ' '
def Bits(a, b):
    s = ' '
    m = 0x80
    while m:
        s += ' ' if (a & m) == 0 else ('1' if b & m else '0')
        m >>= 1
    return s + ' '
def P(fmt, *args):
    out = []; ai = 0; i = 0
    while i < len(fmt):
        c = fmt[i]
        if c != '%': out.append(c); i += 1; continue
        i += 1
        if fmt[i] == '%': out.append('%'); i += 1; continue
        left = zero = False
        while fmt[i] in '-0':
            if fmt[i] == '-': left = True
            else: zero = True
            i += 1
        width = 0
        while fmt[i].isdigit(): width = width * 10 + int(fmt[i]); i += 1
        while fmt[i] == 'l': i += 1
        conv = fmt[i]; i += 1
        arg = args[ai]; ai += 1
        sign = ''
        if conv == 'd':
            n = arg
            if n < 0: sign = '-'; n = -n
            body = str(n)
        elif conv == 'u': body = str(arg & 0xffffffff)
        elif conv == 'X': body = '%X' % (arg & 0xffffffff)
        elif conv == 'c': body = arg; zero = False
        elif conv == 's': body = arg; zero = False
        else: raise Exception(conv)
        pad = width - len(sign) - len(body)
        if pad <= 0: out.append(sign + body)
        elif left: out.append(sign + body + ' ' * pad)
        elif zero: out.append(sign + '0' * pad + body)
        else: out.append(' ' * pad + sign + body)
    return ''.join(out)

# T25 table from the C# source
tbody = src[src.index('T25 = new string[]'):]
T25 = re.findall(r'"([^"]*)"', tbody)
def Lookup25(code):
    return T25[code] if 0 <= code < len(T25) else ' -------- '

def FormatText8D(b, data, first):
    f = [None] * 4
    count = len(data); p = 0; seg = b
    while seg != 0:
        c0 = count; count -= 1
        if c0 == 0: break
        if data[p] == 3: seg -= 1
        p += 1
    if seg != 0:
        f[first] = ' ' * 10; return f
    if count > 40: count = 40
    fld = first; sb = ''
    while True:
        c0 = count; count -= 1
        if c0 == 0: break
        if data[p] == 3: break
        sb += Printable(data[p]); p += 1
        if len(sb) == 10:
            f[fld] = sb; sb = ''
            if fld == 3: break
            fld += 1
    if sb: f[fld] = sb.ljust(10)
    return f
def FormatText8DField0(b):
    r = FormatText8D(b, [], 0)
    return '' if r[0] is None else r[0]

# ---------- translate the switch body of Format() ----------
sw = src[src.index('switch (t)'):src.index('// ---- Type 0x8D')]
funcs = {}; cur = None; lines = []
def cexpr(e):
    e = e.replace('&&', ' and ').replace('||', ' or ')
    e = e.replace('\\u00B0', '°')
    e = re.sub(r'\(int\)', '', e)
    e = re.sub(r'\(char\)', '', e)
    assert '?' not in e and ' / ' not in e and ' % ' not in e, e
    return e
for raw in sw.splitlines():
    line = re.sub(r'//.*$', '', raw).strip()
    if not line or line in ('{', '}') or line.startswith('switch'): continue
    m = re.match(r'case 0x([0-9A-F]{2}):$', line)
    if m or line == 'default:':
        cur = int(m.group(1), 16) if m else 'default'
        funcs[cur] = []; continue
    assert line.endswith(';'), line
    line = line[:-1]
    m = re.match(r'if \((.*?)\) (.*)$', line)
    if m:
        # find matching paren for the condition
        depth = 0
        for j, ch in enumerate(line):
            if ch == '(': depth += 1
            elif ch == ')':
                depth -= 1
                if depth == 0: break
        cond = line[4:j]; stmt = line[j + 2:]
        funcs[cur].append('if ' + cexpr(cond) + ': ' + cexpr(stmt))
    else:
        funcs[cur].append(cexpr(line))
code = {}
for k, body in funcs.items():
    py = 'def f(a, b):\n    A = a; B = b; v = None\n' + ''.join('    ' + s + '\n' for s in body)
    ns = dict(globals())
    exec(py, ns)
    code[k] = (ns['f'], py)

def Format(t, a, b):
    f = code.get(t, code['default'])[0]
    return f(a, b)

tab, gt = pickle.load(open('gt.pkl', 'rb'))
bad = 0
for t in range(256):
    off = tab[t]
    exp = gt[off]
    nbad = 0
    for a in range(256):
        for b in range(256):
            e = exp[a * 256 + b]
            if t == 0x8D:
                continue
            g = Format(t, a, b)
            if g != e:
                nbad += 1
                if nbad <= 3: print('MISMATCH t=%02X a=%d b=%d got=%r exp=%r' % (t, a, b, g, e))
    if nbad: print('type %02X @%04x: %d mismatches' % (t, off, nbad)); bad += 1
print('types with mismatches:', bad)
pickle.dump(None, open('verify_done.pkl', 'wb'))
