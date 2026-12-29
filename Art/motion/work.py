"""Men at work, set by hand: work.py clips DIR | check [name...]
The tool comes first. Where its working end goes and how it is held is written down for every moment of a movement. Both fists keep their places on it and
the body is bent to it: boots that stand, hips and trunk near the lines given here, moved as little and as smoothly as reach, wrists and balance ask for.
Every movement of a kind begins and ends in one pose in which the tool is still for a moment, so any of them can follow any other."""
import sys, os
from author import *
from crossing import CubicSpline, line, calm, rolled, reaches, wound, FRONT, ANKLE, HEEL
from scipy.optimize import least_squares
from scipy.sparse import lil_matrix
from scipy.ndimage import gaussian_filter1d
GRAVITY = 9.81; LEAD, TAIL = 4, 8   # frames before a movement begins and after it ends
dot = lambda a, b: (a*b).sum(-1, keepdims=True); pos = lambda v: np.maximum(v, 0); flat = lambda t, a, b: np.clip((t-a)/(b-a), 0, 1); eased = lambda t, a, b: flat(t, a, b)**2*(3-2*flat(t, a, b))

# ---- the man
def fist(d, u):
    """A fist round a shaft that leaves it at the thumb along d, the fingers going across it along u."""
    s, c = np.sin(GRIP), np.cos(GRIP); u = unit(u-d*dot(u, d)); y = s*d+c*u; z = c*d-s*u; return m2q(np.stack([np.cross(y, z), y, z], -1))
def open_hand(s, fingers, palm):
    """A flat hand: where its fingers point and which way its palm faces."""
    y = unit(fingers); n = unit(palm-y*dot(palm, y)); x = -n if s == 'L' else n; return m2q(np.stack([x, y, np.cross(x, y)], -1))
def bodies(k, bow):
    """Positions and turns of every bone for all frames at once. Arms and legs bend towards their poles, turned by bow round the line from shoulder to wrist and hip to ankle."""
    n = len(k['hips']); p, q = np.zeros((n, 37, 3)), np.zeros((n, 37, 4)); q[..., 3] = 1; e = k.get('as', lambda v: euler(*v.T)); trunk, pelvis = k['trunk'], k['pelvis']; out = {}
    def put(b, turn): i = I[b]; a = rig.parents[i]; p[:, i] = p[:, a]+qrot(q[:, a], rig.offset[i]); q[:, i] = turn
    p[:, 0] = k['hips']; q[:, 0] = e(pelvis); put('Spine', e(pelvis*.45+trunk*.55)); put('Chest', e(trunk)); chest = q[:, I['Chest']]; put('Neck', chest)
    to = unit(k['look']-p[:, I['Neck']]-[0, .12, 0]); el, az = np.degrees(np.arcsin(-to[:, 1])), np.degrees(np.arctan2(to[:, 0], -to[:, 2])); gap = lambda v, m: m*np.tanh(v/m); el, az = trunk[:, 0]+gap(el-trunk[:, 0], 40), trunk[:, 1]+gap((az-trunk[:, 1]+180) % 360-180, 62)
    q[:, I['Neck']] = slerp(chest, euler(el, az, 0*el), .5); put('Head', euler(el, az, trunk[:, 2]*.2))
    for j, s in enumerate('LR'):
        put('Leg'+s, q[:, 0]); hip = p[:, I['Leg'+s]]; ankle, F = k['foot'+s]; knee, out['leg'+s] = reaches(hip, ankle, k['knee'+s], bow[:, 2+j]); hinge = unit(np.cross(ankle-knee, knee-hip)); end = knee+unit(ankle-knee)*rig.shin
        for b, a, c in (('Leg'+s, hip, knee), ('Shin'+s, knee, end)): p[:, I[b]] = a; q[:, I[b]] = limb(hinge, c-a)
        p[:, I['Foot'+s]] = end; q[:, I['Foot'+s]] = qmul(F, rig.tee['Foot'+s]); put('Toe'+s, qmul(k['toe'+s], rig.tee['Toe'+s]))
        put('Clavicle'+s, qmul(chest, rig.tee['Clavicle'+s])); c = I['Clavicle'+s]; palm, H = k['hand'+s]; wrist = palm-qrot(H, D([0, PALM, 0])); top = p[:, c]+qrot(q[:, c], rig.offset[I['Arm'+s]]); r = wrist-top
        more = np.clip(np.linalg.norm(r, axis=-1)-.44, 0, .16)/.16*.32; q[:, c] = qmul(about(unit(np.cross(top-p[:, c], r)), more), q[:, c]); put('Arm'+s, q[:, c]); top = p[:, I['Arm'+s]]
        v = wrist-top; far = out['arm'+s] = np.linalg.norm(v, axis=-1); m = v/far[:, None]; d = np.minimum(far, .5845); along = (rig.arm**2-rig.forearm**2+d*d)/(2*d); off = np.sqrt(np.maximum(rig.arm**2-along**2, 1e-9)); u = unit(k['elbow'+s]-m*dot(k['elbow'+s], m)); w = np.cross(m, u)
        elbow = top+m*along[:, None]+(u*np.cos(bow[:, j])[:, None]+w*np.sin(bow[:, j])[:, None])*off[:, None]; end = elbow+unit(wrist-elbow)*rig.forearm; hinge = unit(np.cross(elbow-top, end-elbow))
        p[:, I['Forearm'+s]] = elbow; p[:, I['Hand'+s]] = end; q[:, I['Arm'+s]] = limb(hinge, elbow-top); q[:, I['Forearm'+s]] = limb(hinge, end-elbow); q[:, I['Hand'+s]] = H
    return p, q, out
def wrists(q, s):
    """How the hand stands to the forearm: bent towards the little finger, towards palm or back, and turned about the forearm from thumb-up; radians."""
    r = qmul(qinv(q[:, I['Forearm'+s]]), q[:, I['Hand'+s]]); x = qrot(r, D([1., 0, 0])); f = qrot(qinv(r), D([0, 1., 0])); return np.arcsin(np.clip(f[:, 2], -1, 1)), np.arcsin(np.clip(f[:, 0], -1, 1)), np.arctan2(-x[:, 2], x[:, 0])
WEIGHS = (('Hips', 11.), ('Spine', 12.), ('Chest', 34.), ('Head', 7.), ('ForearmL', 4.), ('ForearmR', 4.), ('ShinL', 11.), ('ShinR', 11.), ('FootL', 3.), ('FootR', 3.))   # kg, with what he wears
def bears(p, load, pull=None):
    """The point on the ground his weight goes through, with everything that is speeding up or slowing down, what he has on the tool (kg, where) and what pulls at his hands (N away from him, N down, where)."""
    m = sum(w for _, w in WEIGHS); c = sum(p[:, I[b]]*w for b, w in WEIGHS)
    for w, at in load: c = c+at*w[:, None]; m = m+w
    c = c/(m[:, None] if np.ndim(m) else m); a = np.zeros_like(c); a[1:-1] = (c[2:]-2*c[1:-1]+c[:-2])*FPS**2; a = gaussian_filter1d(a, 1.5, axis=0, mode='nearest'); c = c-a*(c[:, 1:2]/(GRAVITY+np.clip(a[:, 1:2], -5, 9))); G = np.reshape(m, (-1, 1))*GRAVITY
    if pull: away, down, at = pull; c = (c*G+at*down[:, None]-away[:, None]*at[:, 1:2]*D([0, 0, 1.]))/(G+down[:, None])
    return c[:, [0, 2]]
def beside(p, a, b):
    """How far a point is from the stretch between a and b."""
    v = b-a; u = np.clip(dot(p-a, v)/np.maximum(dot(v, v), 1e-9), 0, 1); return np.linalg.norm(p-a-v*u, axis=-1)

class Boot:
    """Stands: (from, to, x, z, yaw), and how high the floor is there if it is not the ground. Between two of them it goes through the points given in air, or for a while keeps to something that moves: on = (from, to, where(t))."""
    def __init__(s, *stands, air=None, pitch=None, on=None):
        s.stands, s.on, s.fly = stands, on, []; s.pitch = calm(pitch) if pitch else (lambda t: D([0.])); go = lambda t, a: rolled(a[2], a[3], float(s.pitch(t)[0]), a[4])+[0, *(a[5:] or (0,)), 0]; air = air or {}; down = D([0, -.7, 0.]); off = lambda t, a: (go(t, a)-go(t-1e-3, a))/1e-3
        for a, b in zip(stands, stands[1:]):
            legs = [(a[1], go(a[1], a), off(a[1], a), b[0], go(b[0], b), down)] if on is None else [(a[1], go(a[1], a), off(a[1], a), on[0], on[2](on[0]), down*.4), (on[1], on[2](on[1]), (on[2](on[1]+1e-3)-on[2](on[1]-1e-3))/2e-3, b[0], go(b[0], b), down)]
            for t0, p0, v0, t1, p1, v1 in legs: s.fly.append((t0, t1, line({t0: p0, t1: p1, **{t: v for t, v in air.items() if t0 < t < t1}}, ((1, v0), (1, v1))), a[1], b[0], a[4], b[4]))
    def at(s, t):
        """Ankle, pitch and yaw in degrees, which of heel and ball stand, and whether it bears him."""
        p = float(s.pitch(t)[0])
        for a, b, x, z, w, *h in s.stands:
            if a <= t <= b: return rolled(x, z, p, w)+[0, *(h or (0,)), 0], p, w, (p > -8 and not h, p < 8 and not h), True
        for a, b, f, t0, t1, w0, w1 in s.fly:
            if a <= t <= b: return f(t), p, w0+(w1-w0)*eased(t, t0, t1), (False, False), False
        return s.on[2](t), p, s.stands[0][4], (False, False), True
def on_knee(x, z, heading, pitch=-68):
    """The boot behind a knee that rests on the ground at (x, z): on its toes at the end of the shin."""
    a = np.radians(heading); back = D([-np.sin(a), 0, np.cos(a)]); high = rolled(0, 0, pitch, heading)[1]; ankle = D([x, 0, z])+back*np.sqrt(rig.shin**2-(high-KNEE)**2); own = rolled(0, 0, pitch, heading); return Boot((-9, 99, ankle[0]-own[0], ankle[2]-own[2], heading), pitch={-9: pitch, 99: pitch})
KNEE = .082   # his knee joint over the ground when he kneels on it, with the pad under it

def staged(k):
    """Everything a movement says, at every frame."""
    t = (np.arange(int(round(k['span']*FPS))+LEAD+TAIL)-LEAD)/FPS; when = t if 'way' in k or 'once' in k else t % k['span']; ring = lambda f: D([np.atleast_1d(f(x)) for x in when], float); K = dict(t=when); n = len(t)
    for a in ('hips', 'trunk', 'pelvis', 'look'): K[a] = ring(k[a])
    boots = {s: [k[s].at(x) for x in when] for s in 'LR'}; K['held'] = D([(*a[3], *b[3]) for a, b in zip(boots['L'], boots['R'])])
    for s in 'LR':
        p, w = D([b[1] for b in boots[s]]), D([b[2] for b in boots[s]], float); F = euler(-p, w, 0*p); K['foot'+s] = (D([b[0] for b in boots[s]]), F); K['toe'+s] = np.where((p < -8)[:, None], euler(0*p, w, 0*p), F); ahead = np.stack([np.sin(np.radians(w)), 0*w, -np.cos(np.radians(w))], -1); K['mid'+s] = (K['foot'+s][0]+.05*ahead)[:, [0, 2]]; K['on'+s] = D([b[4] for b in boots[s]])
        K['knee'+s] = (ring(k['knee'+s]) if callable(k['knee'+s]) else np.broadcast_to(D(k['knee'+s], float), (n, 3))) if 'knee'+s in k else unit(ahead+[0, .02, 0]); K['elbow'+s] = ring(k['elbow'+s]) if callable(k['elbow'+s]) else np.broadcast_to(D(k['elbow'+s], float), (n, 3))
    for s, o in (('L', 'R'), ('R', 'L')): K['mid'+s] = np.where((K['on'+s] | ~K['on'+o])[:, None], K['mid'+s], K['mid'+o])
    for s, (x, z) in k.get('spot', {}).items(): K['mid'+s] = np.broadcast_to(D([x, z+.03]), (n, 2))
    K['tools'] = {a: tuple(D(v, float) for v in zip(*[f(x) for x in when])) for a, f in k.get('tools', {}).items()}; return K

def shares(k, s, t):
    """How much of each of its holds a hand has. It goes from one to the next: over a fifth of a second it leaves the one and closes on the other."""
    holds = k['hold'][s]; w = np.zeros((len(holds), len(t)))
    if 'way' in k or 'once' in k: w = D([(eased(t, a, a+.22) if i else 1)*(1-eased(t, holds[i+1][0], holds[i+1][0]+.22) if i+1 < len(holds) else 1)+0*t for i, (a, _) in enumerate(holds)]); return w/w.sum(0)
    for i, (a, _) in enumerate(holds): b = holds[i+1][0] if i+1 < len(holds) else (holds[0][0]+k['span'] if len(holds) > 1 else 99); u = (t-a) % k['span'] if len(holds) > 1 else 0*t+1; gap = (b-a) if len(holds) > 1 else 99; w[i] = eased(u, 0, .22)*(u < gap)+(1-eased(u, gap, gap+.22))*(u >= gap) if len(holds) > 1 else 1
    return w/w.sum(0)
def solved(k, show=False):
    """His body fitted to what his hands and boots do. Unknown at every frame: hips, trunk, elbows, knees and how far round the shaft each fist sits."""
    if 'made' in k: return k['made']
    K = staged(k); t = K['t']; n = len(t); H, T, V = K['hips'].copy(), K['trunk'].copy(), K['pelvis'].copy(); N = 12; size = D([.05]*3+[8.]*3+[.5]*2+[.4]*2+[.5]*2); load = [(D([float(np.atleast_1d(w(x))[0]) for x in t]), a, y) for w, a, y in k.get('load', [])]; force = [D([f(x) for x in t]) for f in k['pull']] if 'pull' in k else None
    share = {s: shares(k, s, t) for s in 'LR'}
    def posed(x):
        x = x.reshape(n, N)*size; q = dict(K, hips=H+x[:, :3], trunk=T+x[:, 3:6], pelvis=V+x[:, 3:6]*.55)
        for j, s in enumerate('LR'):
            palm, hand, seen = 0, None, np.zeros(n)
            for (_, f), w in zip(k['hold'][s], share[s]):
                at, turn = f(K, s, x[:, 10+j]); palm = palm+at*w[:, None]; seen = seen+w; hand = turn if hand is None else slerp(hand, turn, np.where(seen > 1e-9, w/np.maximum(seen, 1e-9), 0))
            q['hand'+s] = (palm, hand)
        return q, *bodies(q, x[:, 6:10]), x
    def cost(x, tell=False):
        q, p, Q, far, y = posed(x); z = y/size; told = {}; out = [z[:, :3]*.7, z[:, 3:6]*.7, z[:, 6:8]*.35, z[:, 8:10]*.6, z[:, 10:]*.3]
        def add(name, v, w): out.append(np.reshape(v, (n, -1))*w); told[name] = np.reshape(v, (n, -1))
        if 'props' not in k: add('balance', pos(beside(bears(p, [(w, K['tools'][a][0]+K['tools'][a][1]*h) for w, a, h in load], force and (*force, (q['handL'][0]+q['handR'][0])/2)), K['midL'], K['midR'])-.05), 9)
        for s in 'LR':
            add('arm'+s, pos(far['arm'+s]-.565)+pos(.24-far['arm'+s]), 45); add('leg'+s, pos(far['leg'+s]-.846)+pos(.30-far['leg'+s]), 45); little, flex, turn = wrists(Q, s); add('wrist'+s, np.stack([pos(little-.55)+pos(-.3-little), pos(np.abs(flex)-.75), pos(np.abs(turn)-1.35)], -1), 3.5)
            by = wound(Q[:, 0], p[:, I['Leg'+s]], p[:, I['Shin'+s]], p[:, I['Foot'+s]]); add('thigh'+s, pos(np.abs(by)-.75), 2.5); add('elbow'+s, pos(.17-beside(p[:, I['Forearm'+s]], p[:, I['Hips']], p[:, I['Neck']])), 25)
        for s, v in k.get('spot', {}).items(): add('knee'+s, p[:, I['Shin'+s]]-D([v[0], KNEE, v[1]]), 60)
        for a, y0, y1, ends, r in k.get('clear', []): o, up, _ = K['tools'][a]; u = np.linspace(0, 1, 6)[:, None, None]; A, B = p[:, I[ends[0]]], p[:, I[ends[1]]]; add('clear', pos(r-np.linalg.norm((o+up*y0)[None, None]+(up*(y1-y0))[None, None]*u[:, None]-(A*(1-u)+B*u)[None], axis=-1)).max((0, 1)), 14)
        return (told, q, p, Q, y) if tell else [o.reshape(n, -1) for o in out]
    first = cost(np.zeros(n*N)); m = sum(o.shape[1] for o in first); even = D([1.6]*3+[1.5]*3+[1.2]*2+[1.]*2+[2.]*2)*7; second = lambda y: (y[2:]-2*y[1:-1]+y[:-2])*even
    fun = lambda x: np.concatenate([np.concatenate(cost(x), 1).reshape(-1), second(x.reshape(n, N)).reshape(-1)]); S = lil_matrix((n*m+(n-2)*N, n*N), dtype=int); b = sum(o.shape[1] for o in first[:5])
    for i in range(n): S[i*m:(i+1)*m, i*N:(i+1)*N] = 1; S[i*m+b, max(0, i-6)*N:min(n, i+7)*N] = 1
    for i in range(n-2):
        for j in range(N): S[n*m+i*N+j, [(i+a)*N+j for a in range(3)]] = 1
    x = least_squares(fun, np.zeros(n*N), jac_sparsity=S.tocsr(), max_nfev=k.get('tries', 14), x_scale=1.).x; told, q, p, Q, y = cost(x, True)
    if show: print(k['name'], 'moved: hips %.0f cm trunk %.0f deg' % (100*np.abs(y[:, :3]).max(), np.abs(y[:, 3:6]).max()), {a: f'{v.max():.2f}@{(int(v.max(1).argmax())-LEAD)/FPS:.2f}' for a, v in told.items() if v.max() > (.015 if a[:3] in ('arm', 'leg', 'kne', 'cle', 'elb') else .1)})
    return q, p, Q

# ---- holds. A tool is where its origin is, which way +Y goes up its handle and which way its +Z looks, as Art/tools.py draws them.
def grip(tool, y, up=False, across='x', back=False):
    """A fist round the handle at y, thumb towards the working end of a spade or, when up, towards the head. The fingers go across it along one of its axes."""
    def f(K, s, by): o, a, z = K['tools'][tool]; u = np.cross(a, z) if across == 'x' else z; u = -u if back else u; d = a if up else -a; return o+a*y, fist(d, qrot(about(d, by), u))
    f.tool, f.shut = tool, True; return f
def laid(palm, fingers, normal, most=.6, shut=False):
    """An open hand at a place of its own, or one closed on something there; it may turn a little on it."""
    def f(K, s, by): v = [D([np.atleast_1d(g(x)) for x in K['t']], float) if callable(g) else np.broadcast_to(D(g, float), (len(K['t']), 3)) for g in (palm, fingers, normal)]; m = unit(v[2]); return v[0], qmul(about(m, most*np.tanh(by/most)), open_hand(s, v[1], m))
    f.tool, f.shut = None, shut; return f
def under(tool, x, y, z, fingers, normal):
    """An open hand on a thing he carries, both given in its own axes."""
    def f(K, s, by): o, a, c = K['tools'][tool]; b = np.cross(a, c); to = lambda v: b*v[0]+a*v[1]+c*v[2]; m = unit(to(normal)); return o+to((x, y, z)), qmul(about(m, .6*np.tanh(by/.6)), open_hand(s, to(fingers), m))
    f.tool, f.shut = tool if tool == 'Bag' else None, False; return f

# ---- the spade
EDGE = .732; TOP, LOW = .10, -.25   # the tip of the blade from its origin, and where the two fists sit
def spade(way):
    """Its tip, how steep it is, how far its handle stands off to his right, and how far it is rolled; the hollow side of a level blade is up."""
    def f(t): x, y, z, el, az, roll = way(t); e, a = np.radians(el), np.radians(az); up = D([-np.sin(a)*np.cos(e), np.sin(e), np.cos(a)*np.cos(e)]); out = qrot(about(up, np.radians(roll)), D([np.sin(a)*np.sin(e), np.cos(e), -np.cos(a)*np.sin(e)])); return D([x, y, z])+up*EDGE, up, out
    return f
SHAFT = [('Spade', -.55, .16, e, r) for e, r in ((('LegL', 'ShinL'), .11), (('LegR', 'ShinR'), .11), (('ShinL', 'FootL'), .085), (('ShinR', 'FootR'), .085), (('Hips', 'Chest'), .17))]
def stroke(name, into, out, r, base):
    """One spade of earth. into: how he gets it, out: where it goes. Both are times and positions; the pose between two spades is base."""
    t1 = max(into['tool']); T = round((t1+max(out['tool']))*FPS)/FPS; j = lambda a: r.uniform(-a, a); shift = D([j(.05), 0, j(.035)]); seam = base['tool']
    def joined(a, bend=None): k = {0: base[a], T: base[a]}; k.update({t: bend(t, v) if bend else v for t, v in into[a].items() if t > 0}); k.update({t1+t: bend(t1+t, v) if bend else v for t, v in out[a].items() if t1+t < T-.02}); return line(k, 'periodic')
    near = lambda t: float(eased(t, 0, .2)*(1-eased(t, t1, t1+.4))); dug = lambda t, v: (v[0]+shift[0]*near(t), v[1], v[2]+shift[2]*near(t), *v[3:])
    k = dict(name=name, span=T, kit='Spade', tools=dict(Spade=spade(joined('tool', dug))), hold=dict(L=[(0, grip('Spade', LOW))], R=[(0, grip('Spade', TOP))]), clear=SHAFT, elbowL=[.6, -.6, .5], elbowR=[-.8, .25, .5], look=calm({**{0: seam[:3], T: seam[:3]}, **{t: v for t, v in into['look'].items() if t > 0}, **{t1+t: v for t, v in out['look'].items()}}))
    for a in ('hips', 'trunk', 'pelvis'): k[a] = joined(a)
    full = [t for t in into['load']]+[t1+t for t in out['load']]; k['load'] = [(calm({0: 1.5, full[0]: 1.5, full[0]+.2: 6.5, full[1]: 6.5, full[1]+.06: 1.5, T: 1.5}), 'Spade', -.6)]; k['L'], k['R'] = base['boots'](into, out, t1, T, k); k.update(base.get('also', {})); return k

UP = dict(tool=(.05, .22, -.70, 64, 24, 0), hips=(.02, .83, .06), trunk=(36, -40, 6), pelvis=(18, -26, 2))
def planted(into, out, t1, T, k):
    """His left boot in front stays where it is. The one behind stands too, rolls on its ball as he turns after the earth, and now and then goes to the blade."""
    if 'step' not in into: return Boot((-9, 99, .15, -.22, -4)), Boot((-9, 99, -.15, .24, -44), pitch={-1: 0, 0: 0, .3: -9, .6*t1: -13, .8*t1: -3, t1+.1: 0, t1+.42: -14, t1+.66: -26, t1+1.0: -10, t1+1.3: 0, T: 0, 9: 0})
    a, b, c, d = into['step']; tread = lambda t: (lambda o, up, z: o-up*(EDGE-.235)-np.cross(up, z)*-.052+D([.0, .095, .118]))(*k['tools']['Spade'](t))
    air = {a+.12: (-.17, .30, .02), a+.24: (-.13, .42, -.30), c+.10: (-.12, .33, -.38), c+.22: (-.17, .24, -.02)}
    return Boot((-9, 99, .15, -.22, -4)), Boot((-9, a, -.15, .24, -44), (d, 99, -.15, .24, -44), air=air, on=(b, c, tread), pitch={-1: 0, a-.18: 0, a: -42, a+.2: -30, b: -6, c: -14, c+.12: -30, d-.1: 0, d: 0, t1+.1: 0, t1+.42: -14, t1+.66: -26, t1+1.0: -10, t1+1.3: 0, T: 0, 9: 0})
UP['boots'] = planted
X0, Z0 = .05, -.74
STAB = dict(tool={.24: (X0, 0, Z0, 66, 24, 0), .33: (X0, -.10, Z0-.01, 66, 24, 0), .60: (X0, -.155, Z0-.015, 64, 24, 0), 1.02: (X0, -.10, Z0-.03, 41, 25, 0), 1.30: (X0+.02, .10, Z0-.05, 21, 28, 0)}, load=(.9,), look={.6: (X0, 0, Z0), 1.2: (X0, .05, Z0)},
    hips={.28: (.03, .78, .0), .6: (.04, .73, -.02), 1.0: (.03, .69, .07), 1.3: (.03, .73, .07)}, trunk={.3: (47, -42, 9), .6: (53, -44, 12), 1.0: (52, -46, 12), 1.3: (45, -42, 8)}, pelvis={.6: (27, -28, 4), 1.0: (28, -30, 4), 1.3: (24, -26, 2)})
STABS = dict(tool={.22: (X0, .0, Z0, 66, 24, 0), .30: (X0, -.06, Z0, 67, 24, 0), .50: (X0+.02, .15, Z0+.03, 63, 25, 0), .60: (X0+.03, .16, Z0+.02, 63, 25, 0), .80: (X0+.05, 0, Z0-.03, 66, 24, 0), .89: (X0+.05, -.10, Z0-.04, 66, 24, 0), 1.14: (X0+.04, -.15, Z0-.04, 63, 24, 0), 1.52: (X0+.02, -.09, Z0-.05, 40, 25, 0), 1.80: (X0+.03, .11, Z0-.06, 20, 28, 0)}, load=(1.4,), look={.6: (X0, 0, Z0), 1.7: (X0, .05, Z0)},
    hips={.26: (.03, .79, .02), .55: (.02, .82, .05), .85: (.04, .77, .0), 1.14: (.04, .73, -.02), 1.5: (.03, .69, .07), 1.8: (.03, .73, .07)}, trunk={.28: (44, -41, 8), .55: (38, -40, 7), .86: (48, -42, 10), 1.14: (53, -44, 12), 1.5: (52, -46, 12), 1.8: (45, -42, 8)}, pelvis={.55: (19, -26, 2), 1.14: (27, -28, 4), 1.5: (28, -30, 4), 1.8: (24, -26, 2)})
SHOVE = dict(tool={.30: (X0, .03, Z0+.10, 38, 24, 0), .42: (X0, -.015, Z0+.05, 31, 24, 0), .78: (X0, -.03, Z0-.18, 27, 24, 0), 1.02: (X0+.01, .02, Z0-.15, 18, 26, 0), 1.24: (X0+.03, .14, Z0-.08, 13, 29, 0)}, load=(.6,), look={.6: (X0, 0, Z0-.1), 1.1: (X0, .05, Z0-.1)},
    hips={.30: (.03, .74, .06), .45: (.03, .70, .04), .78: (.04, .67, -.09), 1.02: (.03, .69, .0), 1.24: (.03, .74, .05)}, trunk={.30: (47, -44, 10), .45: (52, -46, 12), .78: (54, -44, 13), 1.02: (51, -44, 11), 1.24: (45, -41, 8)}, pelvis={.45: (28, -30, 4), .78: (30, -28, 4), 1.24: (24, -26, 2)})
FOOT = dict(step=(.42, .84, 1.24, 1.72), tool={.26: (X0, 0, Z0+.02, 70, 22, 0), .36: (X0, -.045, Z0+.01, 72, 22, 0), .84: (X0, -.05, Z0+.01, 74, 20, 0), 1.0: (X0, -.10, Z0+.005, 74, 20, 0), 1.18: (X0, -.185, Z0, 73, 20, 0), 1.34: (X0, -.18, Z0-.01, 66, 22, 0), 1.72: (X0, -.10, Z0-.03, 41, 25, 0), 2.0: (X0+.02, .10, Z0-.05, 21, 28, 0)}, load=(1.6,), look={.6: (X0, .1, Z0), 1.9: (X0, .05, Z0)},
    hips={.3: (.05, .83, .01), .6: (.10, .87, -.09), .86: (.09, .90, -.16), 1.05: (.07, .87, -.20), 1.22: (.07, .82, -.18), 1.45: (.06, .75, -.04), 1.72: (.04, .70, .06), 2.0: (.03, .73, .07)}, trunk={.3: (40, -38, 7), .6: (34, -30, 3), .86: (30, -24, 0), 1.05: (32, -23, 0), 1.22: (38, -26, 3), 1.45: (47, -38, 9), 1.72: (52, -45, 12), 2.0: (45, -42, 8)}, pelvis={.3: (18, -24, 1), .6: (12, -14, -4), .86: (8, -8, -4), 1.05: (9, -8, -2), 1.22: (14, -12, 0), 1.45: (23, -24, 3), 1.72: (28, -29, 4), 2.0: (24, -26, 2)})
# Over the bank of a trench, breast high beside him; or on to a heap a pace away.
BANK = dict(tool={.22: (.26, .46, -.79, 6, 40, 0), .42: (.60, .88, -.66, -6, 62, 4), .56: (.90, 1.13, -.46, -13, 76, 18), .69: (1.06, 1.23, -.30, -14, 86, 44), .82: (1.07, 1.19, -.26, -10, 89, 50), 1.15: (.80, .76, -.46, 12, 72, 24), 1.46: (.28, .35, -.70, 46, 38, 4), 1.70: 0}, load=(.56,), look={.2: (.6, .5, -1.1), .45: (1.5, .9, -.9), .8: (1.6, .8, -.7), 1.1: (.7, .1, -1.0), 1.4: (X0, 0, Z0)},
    hips={.22: (.04, .82, .04), .42: (.06, .89, .02), .60: (.08, .915, .02), .82: (.07, .91, .03), 1.2: (.04, .86, .05)}, trunk={.22: (35, -22, 3), .42: (24, 10, -1), .58: (18, 30, 0), .72: (16, 38, 2), .95: (20, 28, 2), 1.3: (30, -12, 3)}, pelvis={.25: (15, -8, 0), .45: (9, 10, -2), .65: (7, 18, -2), .95: (9, 12, 0), 1.3: (15, -10, 1)})
HEAP = dict(tool={.20: (.28, .26, -.82, 8, 42, 0), .38: (.62, .46, -.72, 0, 62, 4), .50: (.88, .58, -.56, -5, 74, 20), .62: (1.02, .62, -.42, -6, 82, 52), .74: (1.02, .58, -.38, -3, 84, 62), 1.02: (.72, .44, -.52, 18, 66, 26), 1.26: (.26, .30, -.68, 50, 36, 4), 1.46: 0}, load=(.50,), look={.2: (.6, .3, -1.0), .4: (1.2, .2, -.8), .7: (1.2, .1, -.7), 1.0: (.5, .0, -.9), 1.25: (X0, 0, Z0)},
    hips={.20: (.04, .77, .05), .38: (.07, .81, .02), .54: (.09, .825, .01), .74: (.08, .825, .02), 1.05: (.04, .82, .05)}, trunk={.20: (40, -26, 6), .38: (36, 2, 5), .54: (33, 20, 6), .66: (32, 27, 6), .85: (33, 18, 5), 1.15: (35, -18, 5)}, pelvis={.22: (19, -10, 1), .40: (15, 6, 0), .60: (14, 13, 0), .85: (15, 6, 0), 1.15: (17, -14, 1)})
for e in (BANK, HEAP): t = max(e['tool']); e['tool'][t] = UP['tool']

# On a knee in a hole that is still shallow: the same spade, short strokes, the earth to his left.
def knelt(*_): return Boot((-9, 99, .17, -.34, 6)), on_knee(-.14, .03, 6)
LOW_UP = dict(tool=(.08, .17, -.64, 50, 30, 0), hips=(-.01, .47, .03), trunk=(34, -26, 8), pelvis=(16, -16, 2), boots=knelt, also=dict(spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3), elbowR=[-.8, .1, .5]))
SCRAPE = dict(tool={.20: (.08, 0, -.67, 51, 30, 0), .29: (.08, -.075, -.68, 50, 30, 0), .50: (.08, -.11, -.69, 48, 30, 0), .82: (.08, -.05, -.71, 28, 31, 0), 1.06: (.10, .11, -.71, 13, 35, 0)}, load=(.74,), look={.5: (.08, 0, -.68), 1.0: (.08, .05, -.68)},
    hips={.29: (.0, .455, -.01), .50: (.01, .445, -.03), .82: (-.01, .44, .03), 1.06: (.0, .465, .02)}, trunk={.29: (44, -28, 11), .50: (49, -30, 13), .82: (47, -32, 13), 1.06: (42, -26, 10)}, pelvis={.50: (24, -20, 3), .82: (24, -22, 3), 1.06: (20, -17, 2)})
RAKE = dict(tool={.24: (.10, .05, -.58, 36, 30, 0), .36: (.10, -.01, -.62, 31, 30, 0), .70: (.09, -.02, -.80, 25, 30, 0), .90: (.10, .02, -.77, 16, 32, 0), 1.08: (.11, .12, -.72, 12, 35, 0)}, load=(.55,), look={.5: (.08, 0, -.75), 1.0: (.08, .05, -.72)},
    hips={.24: (.0, .455, .03), .40: (.01, .44, .02), .70: (.02, .44, -.06), 1.08: (.0, .465, .02)}, trunk={.24: (43, -30, 9), .40: (48, -32, 12), .70: (52, -29, 13), 1.08: (42, -26, 10)}, pelvis={.40: (24, -20, 3), .70: (26, -19, 3), 1.08: (20, -17, 2)})
FLICK = dict(tool={.18: (.34, .24, -.70, 4, 48, 0), .34: (.66, .40, -.58, -2, 66, 6), .44: (.84, .48, -.46, -4, 76, 22), .55: (.95, .51, -.35, -4, 83, 54), .67: (.95, .47, -.32, 0, 84, 62), .94: (.62, .37, -.50, 20, 66, 24), 1.15: (.27, .26, -.62, 43, 42, 4), 1.34: 0}, load=(.44,), look={.2: (.6, .2, -.9), .4: (1.1, .15, -.7), .7: (1.1, .1, -.6), .95: (.4, 0, -.8), 1.15: (.08, 0, -.66)},
    hips={.18: (.02, .49, .0), .34: (.04, .50, -.01), .55: (.05, .505, -.02), .94: (.02, .485, .01)}, trunk={.18: (38, -8, 6), .34: (32, 12, 3), .55: (27, 28, 1), .67: (27, 30, 1), .94: (31, 6, 4), 1.15: (33, -16, 7)}, pelvis={.18: (18, -6, 1), .34: (14, 3, 0), .55: (12, 10, -1), .94: (14, -3, 0), 1.15: (16, -12, 2)})
FLICK['tool'][1.34] = LOW_UP['tool']

def pieces(*legs):
    """A way in several smooth parts that meet with whatever speed each of them has there: (points at times, speed at its start, speed at its end)."""
    made = [(min(k), max(k), line(k, ((1, D(a, float)+0*D(k[min(k)], float)), (1, D(b, float)+0*D(k[min(k)], float))))) for k, a, b in legs]
    return lambda t: next(f for a, b, f in made if t <= b or b == made[-1][1])(t)
def breather(name, r, way):
    """He stands his spade up, straightens his back and does nothing for a moment: wipes his brow, or leans on it with both hands and looks about."""
    T = 5.2 if way == 'wipe' else 5.6; k = dict(name=name, span=T, kit='Spade', clear=SHAFT[:4], elbowL=[.6, -.6, .4], elbowR=[-.8, -.1, .5]); x, z = .06, -.50; off = T-.5; up = UP
    k['tool'] = line({0: up['tool'], .5: (x, .03, z, 74, 20, 0), .8: (x, -.015, z, 80, 18, 0), 1.6: (x, -.015, z, 81, 18, 2), T-1.5: (x, -.015, z, 79, 18, -2), T-.75: (x, -.01, z, 78, 19, 0), T-.4: (x, .12, z-.08, 71, 22, 0), T: up['tool']}, 'periodic'); k['tools'] = dict(Spade=spade(k['tool']))
    side = r.choice([-1, 1]); on = grip('Spade', LOW); k['L'] = Boot((-9, 99, .15, -.22, -4)); k['R'] = Boot((-9, 99, -.15, .24, -44))
    if way == 'wipe':
        brow = calm({0: (.3, 1.0, -.2), .5: (.22, .8, -.4), .95: (.22, 1.42, -.40), 1.2: (.15, 1.555, -.335), 1.5: (.06, 1.585, -.345), 1.75: (-.03, 1.57, -.335), 2.0: (.10, 1.45, -.42), 2.35: (.30, 1.05, -.30), 2.8: (.33, .82, -.06), T-1.1: (.33, .82, -.04), T: (.25, .7, -.3)}); f = calm({0: (0, -.5, -1), .8: (-.5, .8, -.5), 1.2: (-.9, .4, -.1), 1.75: (-.95, .3, .1), 2.1: (-.5, -.1, -.8), 2.7: (0, -1, -.15), T: (0, -1, -.3)}); m = calm({0: (-1, 0, 0), .8: (0, .2, 1), 1.75: (.1, .1, 1), 2.1: (-.6, -.5, .5), 2.7: (-1, 0, .1), T: (-1, 0, 0)})
        k['hold'] = dict(L=[(0, on), (.42, laid(brow, f, m, .4)), (T-.75, on)], R=[(0, grip('Spade', TOP))])
        k['trunk'] = line({0: up['trunk'], .5: (18, -26, 3), 1.0: (12, -18, 4), 1.75: (10, -14, 0), 2.6: (7, -12, 3), T-1.3: (9, -16, 3), T-.7: (16, -24, 3), T: up['trunk']}, 'periodic'); k['pelvis'] = line({0: up['pelvis'], .6: (8, -20, 1), 1.5: (2, -16, 3), T-1.3: (2, -18, 3), T-.6: (8, -22, 2), T: up['pelvis']}, 'periodic')
        k['hips'] = line({0: up['hips'], .5: (.01, .89, .05), .9: (-.02, .928, .04), 1.8: (-.035, .930, .03), 2.8: (-.04, .926, .03), T-1.3: (-.03, .926, .04), T-.6: (.0, .89, .05), T: up['hips']}, 'periodic'); k['look'] = calm({0: up['tool'][:3], .7: (0, .9, -1.4), 1.2: (0, 1.0, -2.2), 1.8: (-.2, 1.2, -2.5), 2.6: (side*2.2, 1.35, -3), T-1.9: (-side*2.4, 1.3, -2.6), T-1.1: (0, .6, -1.5), T-.5: (.05, 0, -.8), T: up['tool'][:3]})
    else:
        k['hold'] = dict(L=[(0, on), (.55, under('Spade', .0, .235, -.005, (.75, -.1, -.65), (0, -1, 0))), (T-.85, on)], R=[(0, grip('Spade', TOP))])
        k['trunk'] = line({0: up['trunk'], .55: (22, -22, 3), 1.1: (17, -10, 2), 2.2: (18, -4, 4), T-1.6: (16, -12, 0), T-.8: (20, -22, 2), T: up['trunk']}, 'periodic'); k['pelvis'] = line({0: up['pelvis'], .7: (9, -18, 1), 1.5: (5, -10, 4), T-1.6: (5, -14, 3), T-.7: (9, -22, 2), T: up['pelvis']}, 'periodic')
        k['hips'] = line({0: up['hips'], .55: (.02, .88, .05), 1.0: (.03, .915, .05), 2.2: (.05, .920, .05), T-1.5: (.04, .918, .06), T-.6: (.02, .88, .05), T: up['hips']}, 'periodic'); k['look'] = calm({0: up['tool'][:3], .7: (0, .8, -1.6), 1.3: (side*2.6, 1.3, -2.6), 2.5: (side*2.4, 1.25, -2.4), 3.1: (-side*2.8, 1.3, -2.2), 4.2: (-side*2.6, 1.2, -2.2), T-.8: (.05, .2, -1.0), T: up['tool'][:3]})
    return k

# ---- the mallet
def mallet(way):
    """The fist that swings it, how far the handle is raised (0 level with the head away from him, 90 upright, beyond that back over his shoulder) and which way it points; the +Z face strikes."""
    def f(t): x, y, z, up, az = way(t); e, a = np.radians(up), np.radians(az); return D([x, y, z]), D([np.sin(a)*np.cos(e), np.sin(e), -np.cos(a)*np.cos(e)]), D([np.sin(a)*np.sin(e), -np.cos(e), -np.cos(a)*np.sin(e)])
    return f
def stake(way):
    """A stake or picket in the other fist: where its head is, and how far it leans to his left and towards him."""
    def f(t): x, y, z, a, b = way(t); up = unit(D([np.tan(np.radians(a)), 1, np.tan(np.radians(b))])); out = unit(D([0, 0, 1.])-up*up[2]); return D([x, y, z])-up*.17, up, out
    return f
HEAD, FACE = .278, .079
DOWN = dict(iron='Stake', at=(.03, .57, -.48), top=(-.33, 1.03, -.14, 122, 12), az=22, hips=((-.01, .468, -.005), (-.03, .49, .04)), trunk=((25, 10, 5), (12, -22, -3)), pelvis=((11, 0, 1), (5, -14, -1)), look=(.03, .57, -.48), boots=knelt, also=dict(spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3)), raised=13, struck=7)
STOOD = dict(iron='Picket', at=(.07, 1.04, -.46), top=(-.31, 1.52, -.13, 126, 6), az=13, hips=((.02, .885, -.02), (-.02, .925, .04)), trunk=((17, 3, 5), (3, -24, -4)), pelvis=((9, -8, 1), (2, -20, -2)), look=(.07, 1.04, -.46), boots=lambda: (Boot((-9, 99, .16, -.18, 2)), Boot((-9, 99, -.16, .20, -36))), also={}, raised=15, struck=8)
def hammering(name, r, b, powers, shake):
    """Blows with a rest between them. The iron gives a little under every one, and his left hand goes down with it; at the end he sets it straight."""
    X, H, Z = b['at']; az = b['az']; a = D([np.sin(np.radians(az)), 0, -np.cos(np.radians(az))]); touch = lambda h, up=0: D([X, h+FACE, Z, 0, 0])+D([*(-a*HEAD*np.cos(np.radians(up))-[0, HEAD*np.sin(np.radians(up)), 0]), up, az]); legs, iron, body = [], {}, {n: {} for n in ('hips', 'trunk', 'pelvis')}; t, h = 0., H; sink = r.uniform(.006, .010, len(powers))
    def lean(t, u, j=0.): [body[n].__setitem__(t, tuple(D(b[n][0])*(1-u)+D(b[n][1])*u+j)) for n in body]
    lean(0, .22); iron[0] = (X, h, Z, 0, 0); beats = []
    for i, w in enumerate(powers):
        up, dn, rest = b['raised']+int(r.integers(-1, 2)), b['struck'], int(r.integers(4, 8)); T1, T2 = t+up/FPS, t+(up+dn)/FPS; c, top = touch(h, 3), D(b['top'], float)+[r.normal(0, .015), r.normal(0, .015), r.normal(0, .012), r.normal(0, 4), r.normal(0, 4)]; top = c+(top-c)*w; mix = lambda u, v, side=0.: c+(top-c)*D([u, u, u, v, u])+[side, 0, 0, 0, 0]
        legs.append(({t: c, t+.34*(T1-t): mix(.26, .24, -.035*w), t+.68*(T1-t): mix(.74, .72, -.03*w), T1: top}, 0, 0)); g = touch(h-sink[i], -2); speed = (g-touch(h+.05, 14))/(1/FPS*1.05)
        legs.append(({T1: top, T1+.45*(T2-T1): g+(top-g)*D([.80, .82, .84, .86, .8]), T1+.76*(T2-T1): g+(top-g)*D([.40, .40, .42, .42, .4]), T2: g}, 0, speed)); h -= sink[i]
        legs.append(({T2: g, T2+2/FPS: touch(h+.022*w, 7), T2+4/FPS: touch(h, 3)}, (0, .5*w, 0, 120*w, 0), 0)); beats.append(T2)
        iron[T2-.5/FPS], iron[T2+.5/FPS] = (X, h+sink[i], Z, 0, 0), (X, h, Z, 0, 0); lean(T1, w); lean(T2+.02, 0); t = T2+rest/FPS; lean(t, .10+.1*(i+1 == len(powers))); legs.append(({T2+4/FPS: touch(h, 3), t: touch(h, 3)}, 0, 0)) if rest > 4 else None
    e = t; d = (H-h); s = shake
    if s:   # is it firm? He takes the mallet off it, pulls it to and fro and sets it upright
        legs.append(({e: touch(h, 3), e+.3: touch(h, 3)+[-.10, .05, .07, 18, 6], e+1.1: touch(h, 3)+[-.11, .06, .07, 16, 7], e+1.5: touch(H, 3)}, 0, 0)); iron.update({e+.25: (X, h, Z, 0, 0), e+.45: (X+.035, h+d*.3, Z+.01, 6, 2), e+.68: (X-.03, h+d*.6, Z-.01, -5, -2), e+.92: (X+.012, H, Z, 2, 1), e+1.12: (X, H, Z, 0, 0), e+1.5: (X, H, Z, 0, 0)}); lean(e+.45, .3, -1e-3); lean(e+.95, .15); T = e+1.5
    else: legs.append(({e: touch(h, 3), e+.35: touch(H, 3)+[0, .02, 0, 4, 0], e+.6: touch(H, 3)}, 0, 0)); iron.update({e+.1: (X, h, Z, 0, 0), e+.4: (X, H, Z, 0, 0), e+.6: (X, H, Z, 0, 0)}); T = e+.6
    lean(T, .22); L, R = b['boots'](); k = dict(name=name, span=T, kit='Mallet', tools={'Mallet': mallet(pieces(*legs)), b['iron']: stake(calm(iron))}, hold=dict(R=[(0, grip('Mallet', 0, True, 'z'))], L=[(0, grip(b['iron'], 0, True, 'z', True))]), elbowL=[.7, -.7, .1], elbowR=[-.8, -.5, .1], L=L, R=R, look=lambda t: D(b['look'], float), beats=beats, **b['also'])
    k.update({n: line(v, 'periodic') for n, v in body.items()}); return k

# ---- sandbags, 48 by 23 by 15 cm: X along it, Y through it, Z towards him
def sack(way):
    def f(t): x, y, z, turn, lean, roll = way(t); q = euler(lean, turn, roll); return D([x, y, z]), qrot(q, Y), qrot(q, Z)
    return f
def bagging(name, r, high, how='pat'):
    """From the pile beside him on to the wall in front of him: round with two steps, down into his knees, up with it held to him, back, down, and beaten flat.
    Or trodden flat, low down; or set on the edge, shoved home and beaten with both fists. Until 2.3 s all of them are the same, since he may still find the wall higher than he thought."""
    treads, shoves = how == 'tread', how == 'shove'; T = 5.8 if treads else 5.4; w = high+.078; far = -.50-.05*high; down = np.interp(high, [.08, .45, .85], [0, .5, 1.]); k = dict(name=name, span=T, kit='Bag', elbowL=[.75, -.55, .35], elbowR=[-.75, -.55, .35])
    bag = {0: (-.62, .16, -.26, -62, 0, 0), 1.10: (-.62, .16, -.26, -62, 0, 0), 1.30: (-.58, .28, -.25, -62, 4, 0), 1.62: (-.49, .66, -.23, -60, 10, 0), 1.85: (-.42, .84, -.26, -50, 12, 0), 2.25: (-.18, .90, -.40, -22, 12, 0), 2.6: (-.02, max(.80, w+.10), -.43, -3, 8, 0), **({2.95: (.0, w+.03, far+.12, 0, 3, 0), 3.05: (0, w+.005, far+.11, 0, 0, 0), 3.18: (0, w+.005, far+.11, 0, 0, 0), 3.42: (0, w, far, 0, 0, 0)} if shoves else {3.05: (.0, w+.05, far+.01, 0, 2, 0), 3.2: (0, w, far, 0, 0, 0)}), T-.01: (0, w, far, 0, 0, 0), T: (0, w, far, 0, 0, 0)}
    k['tools'] = dict(Bag=sack(calm(bag))); k['seen'] = dict(Bag=(1.08, T-.35)); hang = lambda s: laid((.27*s, .80, -.10), (0, -1, -.25), (-s, 0, .15), .5); ends = lambda s: under('Bag', .212*s, -.052, .0, (-.30*s, -.05, -1), (-.6*s, .8, 0))
    pat = lambda s, a, b: laid(calm({0: (.1*s, w+.4, far+.1), a: (.12*s, w+.26, far+.05), a+.16: (.11*s, w+.092, far), a+.30: (.11*s, w+.20, far+.03), a+.44: (.10*s, w+.090, far), a+.62: (.12*s, w+.22, far+.04), b: (.2*s, w+.3, far+.15), T: (.2*s, w+.4, far+.2)}), (-.15*s, -.12, -1), (0, -1, 0))
    k['hold'] = dict(L=[(0, hang(1)), (.62, ends(1)), (3.22, laid((.255, w+.02, far+.05), (-.1, .15, -1), (-1, -.1, 0))), (4.35, hang(1))], R=[(0, hang(-1)), (.70, ends(-1)), (3.26, pat(-1, 3.45, 4.2)), (4.3, hang(-1))])
    if treads: k['hold'] = dict(L=[*k['hold']['L'][:2], (3.26, hang(1))], R=[*k['hold']['R'][:2], (3.30, hang(-1))])
    if shoves:   # palms flat against its near side, then the little fingers' side of both fists by turns
        push = lambda s: laid(calm({0: (.11*s, w+.02, far+.25), 3.12: (.11*s, w+.02, far+.235), 3.42: (.11*s, w+.02, far+.125), 9: (.11*s, w+.02, far+.13)}), (.15*s, .55, -.8), (0, -.55, -.8))
        def fist(s, hits): return laid(calm({0: (.12*s, w+.25, far+.12), **{t: (.10*s, w+.115, far-.01) for t in hits}, **{t-.17: (.12*s, w+.30, far+.06) for t in hits}, 4.35: (.16*s, w+.24, far+.12), 9: (.2*s, w+.3, far+.2)}), (-.3*s, -.1, -1), (-s, 0, -.1), .4, True)
        k['hold'] = dict(L=[*k['hold']['L'][:2], (3.02, push(1)), (3.46, fist(1, (3.93, 4.28))), (4.38, hang(1))], R=[*k['hold']['R'][:2], (3.02, push(-1)), (3.46, fist(-1, (3.74, 4.11))), (4.36, hang(-1))])
    k['L'] = Boot((-9, .38, .13, -.10, 4), (.74, 1.72, -.12, -.27, -50), (2.10, 99, .13, -.10, 4), air={.55: (.02, .19, -.20), 1.9: (.02, .19, -.19)}, pitch={-9: 0, .3: 0, .42: -14, .74: 6, .8: 0, 1.68: 0, 1.78: -14, 2.10: 6, 2.18: 0, 99: 0}); on = lambda y: (-.03, high+.156+.095+y, far+.05); tread = {3.98: (-.06, high+.42, far+.18), 4.14: on(.03), 4.22: on(-.015), 4.32: on(-.015), 4.46: on(.09), 4.58: on(-.02), 4.72: on(-.02), 4.94: (-.09, .34, -.22)} if treads else {}
    k['R'] = Boot((-9, .02, -.13, .06, -8), (.42, 2.0, -.31, .21, -72), *(((2.42, 3.72, -.13, .06, -8), (5.18, 99, -.13, .06, -8)) if treads else ((2.42, 99, -.13, .06, -8),)), air={.22: (-.24, .20, .15), 2.2: (-.23, .20, .14), **tread}, pitch={-9: 0, 0: 0, .06: -12, .42: 6, .48: 0, 1.96: 0, 2.06: -14, 2.42: 6, 2.50: 0, **({3.68: 0, 3.80: -14, 4.10: 0, 5.0: 0, 5.18: 6, 5.26: 0} if treads else {}), 99: 0})
    lo = lambda a, b: a+(b-a)*down; k['hips'] = line({0: (0, .925, .02), .4: (-.08, .88, .03), .75: (-.16, .74, .02), 1.12: (-.20, .60, .0), 1.35: (-.19, .66, .0), 1.62: (-.17, .82, .02), 1.9: (-.12, .885, .04), 2.3: (-.02, .89, .03), 2.65: (0, lo(.83, .90), .0), 3.08: (0, lo(.67, .905), -.02), **({3.45: (0, .76, .0), 3.75: (.06, .89, .0), 4.05: (.10, .915, -.03), 4.24: (.075, .895, -.07), 4.44: (.09, .912, -.05), 4.62: (.075, .892, -.07), 4.95: (.09, .91, -.01), 5.25: (.03, .92, .01)} if treads else {3.5: (0, lo(.68, .905), -.01), 4.15: (0, lo(.72, .91), .0), 4.7: (0, lo(.86, .92), .02)}), T: (0, .925, .02)}, 'periodic')
    k['trunk'] = line({0: (8, 0, 0), .4: (20, -34, 0), .75: (38, -58, 0), 1.12: (54, -64, 0), 1.35: (47, -63, 0), 1.62: (24, -60, 0), 1.9: (10, -48, 0), 2.3: (6, -18, 0), 2.65: (lo(20, 8), -3, 0), 3.08: (lo(50, 15), 0, 0), **({3.45: (34, 0, 0), 3.75: (17, 2, 2), 4.05: (12, 4, 3), 4.24: (18, 3, 2), 4.44: (13, 4, 3), 4.62: (18, 3, 2), 4.95: (12, 2, 2), 5.3: (9, 0, 0)} if treads else {3.18: (lo(47, 14), 0, 0), 3.42: (lo(52, 23), 0, 0), 3.74: (lo(46, 16), 5, 1), 3.93: (lo(46, 16), -5, -1), 4.11: (lo(46, 16), 5, 1), 4.28: (lo(45, 16), -4, -1), 4.75: (lo(22, 9), 0, 0)} if shoves else {3.5: (lo(47, 14), 2, -2), 4.15: (lo(43, 13), 2, -2), 4.7: (lo(22, 9), 0, 0)}), T: (8, 0, 0)}, 'periodic'); k['pelvis'] = line({0: (3, 0, 0), .4: (9, -28, 0), .75: (18, -52, 0), 1.12: (28, -60, 0), 1.62: (12, -57, 0), 1.9: (5, -42, 0), 2.3: (2, -14, 0), 3.08: (lo(26, 6), 0, 0), **({3.75: (6, 0, 2), 4.24: (6, 4, 2), 4.62: (6, 4, 2), 5.2: (3, 0, 0)} if treads else {4.15: (lo(22, 6), 0, 0), 4.7: (lo(10, 4), 0, 0)}), T: (3, 0, 0)}, 'periodic')
    k['look'] = calm({0: (0, .5, -1.4), .3: (-.7, .2, -.5), 1.5: (-.7, .3, -.4), 1.9: (-.3, .5, -.9), 2.3: (0, w, far), T-1.1: (0, w, far), T-.6: (0, .6, -1.6), T: (0, .5, -1.4)}); k['load'] = [(calm({0: 0, 1.2: 0, 1.32: 18, 3.05: 18, 3.2: 0, T: 0}), 'Bag', 0)]; k['clear'] = [('Bag', -.01, .01, e, .19) for e in (('LegL', 'ShinL'), ('LegR', 'ShinR'))]+[('Bag', -.01, .01, ('Hips', 'Chest'), .25)]; k['until'] = T-.65; return k   # half up again he turns to the next one
def tying(name, r, settles=False):
    """On a knee with a full bag upright before him: gathers its neck, winds the cord round it, pulls it tight twice, tips it over to his left and fetches the next.
    Or he lifts it by the neck and drops it twice, so that the earth settles, and beats its side flat before he tips it over."""
    T = 5.6; x, z = .02, -.44; k = dict(name=name, span=T, kit='Bag', elbowL=[.75, -.6, .2], elbowR=[-.75, -.6, .2], spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3)); k['L'], k['R'] = knelt()
    k['tools'] = dict(Bag=sack(calm({0: (x, .245, z, 0, 0, 90), 2.35: (x, .245, z, 0, 0, 90), 2.55: (x+.03, .24, z, 0, 0, 78), 2.95: (.27, .12, z, 0, 0, 12), 3.05: (.31, .085, z, 0, 0, 0), 3.4: (.31, .085, z, 0, 0, 0), 3.43: (-.52, .245, -.28, -20, 0, 90), 3.7: (-.50, .255, -.28, -20, 0, 88), 4.25: (-.10, .26, z+.04, -4, 0, 86), 4.45: (x, .245, z, 0, 0, 90), T: (x, .245, z, 0, 0, 90)}))); k['seen'] = dict(Bag=(-1, 9)); neck = (x+.005, .515, z)
    wind = {.40+i*.105: (x-.02+.075*np.cos(a), .50+.004*i, z+.075*np.sin(a)) for i, a in enumerate(np.radians(-90-np.arange(0, 13)*90))}; wind.update({0: (-.12, .56, z+.12), .2: (-.10, .52, z+.10), 1.75: (-.13, .53, z+.14), 1.9: (-.20, .56, z+.21), 2.02: (-.10, .53, z+.12), 2.2: (-.21, .57, z+.22), 2.4: (-.12, .52, z+.12), T: (-.12, .56, z+.12)})
    top = lambda y=.235: grip('Bag', 0); held_neck = laid(neck, (-.5, -.25, -.8), (-.8, .1, .55), .5, True); over = under('Bag', .10, 0, .10, (-.2, 0, -1), (0, .2, -1)); gather = lambda s: laid(calm({0: (x+.10*s, .50, z+.02), 4.4: (x+.13*s, .46, z+.02), 4.75: (x+.12*s, .50, z+.01), 5.0: (x+.10*s, .44, z+.02), 5.3: (x+.09*s, .52, z), T: (x+.08*s, .52, z)}), (-.25*s, .2, -1), (-s, 0, .1))
    k['hold'] = dict(L=[(0, held_neck), (2.3, laid(calm({0: neck, 2.3: neck, 2.55: (x-.05, .43, z+.03), 2.95: (.22, .24, z+.02), 3.1: (.26, .19, z+.02), 3.4: (.24, .26, z+.05), 9: (.2, .4, z)}), (.35, -.15, -1), (.75, -.55, 0))), (3.75, gather(1)), (5.1, held_neck)], R=[(0, laid(line(wind), (.55, .1, -.8), (.6, -.1, .75), .7, True)), (2.45, laid(calm({0: (-.3, .4, -.3), 2.9: (-.25, .42, -.3), 3.3: (-.51, .50, -.24), 3.7: (-.50, .515, -.25), 4.25: (-.12, .53, z+.06), 4.45: (-.03, .52, z), 9: (-.03, .52, z)}), (.2, -.35, -.9), (.5, -.75, .2), .6, True)), (4.4, gather(-1)), (5.25, laid(line(wind), (.55, .1, -.8), (.6, -.1, .75), .7, True))])
    k['hips'] = line({0: (-.01, .475, .02), .8: (0, .47, .01), 1.72: (0, .468, .01), 1.92: (-.01, .485, .04), 2.2: (-.01, .485, .045), 2.6: (.01, .47, .01), 3.0: (.03, .455, .0), 3.4: (-.03, .465, .02), 3.75: (-.05, .46, .02), 4.3: (-.01, .48, .03), 5.0: (0, .47, .01), T: (-.01, .475, .02)}, 'periodic')
    k['trunk'] = line({0: (24, 0, 2), .8: (28, 2, 2), 1.72: (29, 2, 2), 1.92: (18, -4, 0), 2.03: (25, 0, 1), 2.2: (16, -5, 0), 2.6: (28, 8, 4), 3.0: (36, 24, 9), 3.4: (32, -10, -6), 3.75: (34, -28, -10), 4.3: (24, -6, -1), 4.75: (29, 0, 1), T: (24, 0, 2)}, 'periodic'); k['pelvis'] = line({0: (9, -4, 0), 1.7: (12, -2, 0), 2.2: (5, -6, 0), 3.0: (15, 8, 1), 3.7: (14, -14, -1), 4.4: (9, -5, 0), T: (9, -4, 0)}, 'periodic'); k['look'] = calm({0: neck, 2.2: neck, 2.9: (.3, .1, z), 3.3: (-.5, .3, -.3), 4.2: (x, .4, z), T: neck})
    if settles:   # lifted by the neck and let fall: a tenth of a metre takes .14 s
        up = calm({0: 0, .40: 0, .72: .10, .78: .10, .92: 0, 1.12: 0, 1.42: .115, 1.48: .115, 1.63: 0, 9: 0}); bag = k['tools']['Bag']; k['tools']['Bag'] = lambda t: (bag(t)[0]+[0, float(up(t)[0]), 0], *bag(t)[1:]); high = lambda s, dx: (lambda t: D([x+dx, .515+float(up(t)[0]), z+.01*s]))
        side = calm({0: (x-.10, .50, z+.05), 1.75: (x-.12, .44, z+.04), 1.86: (x-.10, .30, z+.02), 1.97: (x-.20, .38, z+.08), 2.09: (x-.10, .24, z+.02), 2.2: (x-.18, .34, z+.08), 2.5: (-.3, .4, -.3), T: (-.3, .4, -.3)})
        L, R = k['hold']['L'], k['hold']['R']; k['hold'] = dict(L=[(0, laid(high(1, .03), (-.35, -.35, -.85), (-.85, .1, .4), .5, True)), *L[1:]], R=[(0, laid(high(-1, -.03), (.35, -.35, -.85), (.85, .1, .4), .6, True)), (1.62, laid(side, (.25, -.25, -.9), (.95, 0, .2), .6)), *R[1:]]); k['load'] = [(calm({0: 0, .42: 0, .55: 16, .78: 16, .82: 0, 1.14: 0, 1.27: 16, 1.48: 16, 1.52: 0, T: 0}), 'Bag', 0)]
        k['hips'] = line({0: (0, .47, .01), .40: (0, .46, .0), .75: (0, .50, .04), .95: (0, .462, .0), 1.12: (0, .46, .0), 1.45: (0, .505, .045), 1.66: (0, .462, .0), 2.1: (-.01, .468, .0), 2.6: (.01, .47, .01), 3.0: (.03, .455, .0), 3.4: (-.03, .465, .02), 3.75: (-.05, .46, .02), 4.3: (-.01, .48, .03), 5.0: (0, .47, .01), T: (0, .47, .01)}, 'periodic')
        k['trunk'] = line({0: (28, 0, 1), .40: (32, 0, 0), .75: (17, -2, 0), .95: (30, 0, 0), 1.12: (32, 0, 0), 1.45: (15, 2, 0), 1.66: (31, 0, 0), 1.9: (30, 10, 2), 2.1: (33, 12, 3), 2.6: (28, 8, 4), 3.0: (36, 24, 9), 3.4: (32, -10, -6), 3.75: (34, -28, -10), 4.3: (24, -6, -1), 4.75: (29, 0, 1), T: (28, 0, 1)}, 'periodic')
    return k

def scooping(name, r):
    """On a knee he takes a bag by both corners and shakes it down; then one hand keeps its mouth open and the other scoops loose earth into it, three times."""
    T = 5.4; x, z = .04, -.46; mouth = D([x-.02, .56, z]); k = dict(name=name, span=T, kit='Bag', elbowL=[.75, -.6, .2], elbowR=[-.75, -.6, .2], spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3)); k['L'], k['R'] = knelt()
    hop = calm({0: 0, .25: 0, .40: .045, .50: 0, .68: 0, .83: .05, .94: 0, 9: 0}); k['tools'] = dict(Bag=lambda t: sack(lambda t: (x, .245+float(hop(t)[0]), z, 0, 0, 90))(t)); k['seen'] = dict(Bag=(-1, 9))
    dig = [1.32+i*1.27+[0, .05, 0][i] for i in range(3)]; way, palm, tips, trunk, hips, look = {}, {}, {}, {}, {}, {}
    for i, t in enumerate(dig):   # down in front of him, a hand's length towards him through the earth, up over the mouth, turned out over it
        j = D([-.27+.05*i+r.uniform(-.015, .015), .035, -.50+r.uniform(-.02, .02)]); way.update({t: j+[0, .05, -.09], t+.12: j+[0, 0, -.08], t+.34: j+[0, .0, .06], t+.50: j+[.02, .10, .08], t+.78: mouth+[-.06, .05, .05], t+.92: mouth+[-.03, .03, .02], t+1.06: mouth+[-.09, .05, .05]})
        palm.update({t: (.1, -.75, .65), t+.34: (.1, -.35, .93), t+.52: (.15, .85, .4), t+.76: (.2, .9, .2), t+.92: (.85, -.35, .1), t+1.08: (.4, -.7, .5)}); tips.update({t: (.1, -.7, -.7), t+.34: (.15, -.85, -.35), t+.52: (.35, -.1, -.9), t+.76: (.6, 0, -.8), t+.92: (.45, -.35, -.8), t+1.08: (.2, -.5, -.85)})
        trunk.update({t+.12: (45, -13, -5), t+.36: (44, -13, -5), t+.80: (29, 0, 0)}); hips.update({t+.2: (-.01, .452, .0), t+.8: (0, .472, .015)}); look.update({t: j, t+.4: j, t+.75: mouth, t+1.0: mouth})
    for d, v in ((way, (-.12, .54, z+.06)), (palm, (.85, .1, .4)), (tips, (.35, -.35, -.85))): d[0] = d[T-.1] = d[9] = v
    corner = lambda s, dx: (lambda t: D([x+dx, .515+float(hop(t)[0]), z+.01*s])); hold = laid(lambda t: D([x+.055, .505+float(hop(t)[0]), z+.02]), (-.35, -.35, -.85), (-.85, .1, .4), .5, True)
    k['hold'] = dict(L=[(0, hold)], R=[(0, laid(corner(-1, -.03), (.35, -.35, -.85), (.85, .1, .4), .6, True)), (1.02, laid(calm(way), calm(tips), calm(palm), .6))])
    trunk.update({.2: (28, 0, 1), .40: (22, 0, 0), .52: (28, 0, 0), .83: (21, 0, 0), .96: (28, 0, 0)}); hips.update({.2: (0, .468, .01), .4: (0, .482, .02), .52: (0, .466, .01), .83: (0, .483, .02), .96: (0, .468, .01)}); look.update({1.0: mouth})
    k['trunk'] = trunk = line({0: (27, 0, 1), **trunk, T: (27, 0, 1)}, 'periodic'); k['pelvis'] = lambda t: trunk(t)*[.42, .35, .2]-[0, 3, 0]; k['hips'] = line({0: (0, .47, .01), **hips, T: (0, .47, .01)}, 'periodic'); k['look'] = calm({0: mouth, **look, T: mouth}); return k

# ---- the wire, and what is done with bare hands
def strand(way):
    """Something between his two fists that runs across him: its middle and how far it dips to his left."""
    def f(t): x, y, z, dip = way(t); a = np.radians(dip); return D([x, y, z]), D([np.cos(a), -np.sin(a), 0]), D([0, 0, 1.])
    return f
FEET = lambda: (Boot((-9, 99, .17, -.16, 8)), Boot((-9, 99, -.17, .16, -20)))
def hauling(name, r, much=1.):
    """Takes hold of the coil with both hands, throws his weight back against it, twice, and treads it down where it belongs."""
    T = 3.4; k = dict(name=name, span=T, kit='Strand', elbowL=[.8, -.5, .3], elbowR=[-.8, -.5, .3]); k['L'], k['R'] = FEET(); k['tools'] = dict(Strand=strand(line({0: (0, .60, -.56, 0), .30: (0, .57, -.58, 0), .75: (0, .80, -.36, -4), .95: (0, .86, -.27, -6), 1.25: (0, .72, -.46, 0), 1.50: (.02, .68, -.52, 3), 1.90: (.02, .86, -.30, 6), 2.05: (.02, .88, -.26, 6), 2.45: (.01, .56, -.56, 0), 2.65: (.0, .46, -.60, 0), 2.95: (.0, .52, -.58, 0), T: (0, .60, -.56, 0)}, 'periodic')))
    k['hold'] = dict(L=[(0, grip('Strand', .23, False, 'z', True))], R=[(0, grip('Strand', -.23, True, 'z', True))]); k['hips'] = line({0: (0, .84, .02), .30: (0, .81, .0), .75: (-.01, .87, .10), .95: (-.01, .885, .15), 1.25: (0, .86, .07), 1.5: (0, .85, .03), 1.9: (.01, .88, .13), 2.05: (.01, .885, .15), 2.45: (0, .79, .0), 2.65: (0, .75, -.03), 2.95: (0, .79, .0), T: (0, .84, .02)}, 'periodic')
    k['trunk'] = line({0: (34, -2, 0), .30: (39, 0, 0), .75: (18, -6, -2), .95: (9, -8, -3), 1.25: (25, -2, 0), 1.5: (31, 2, 1), 1.9: (12, 8, 3), 2.05: (9, 9, 3), 2.45: (37, 0, 0), 2.65: (45, 0, 0), 2.95: (42, -1, 0), T: (34, -2, 0)}, 'periodic'); k['pelvis'] = line({0: (15, -4, 0), .95: (0, -8, 0), 1.45: (13, -2, 0), 2.05: (0, 2, 0), 2.65: (22, -3, 0), T: (15, -4, 0)}, 'periodic'); k['look'] = calm({0: (0, .5, -.7), 1.0: (0, .8, -1.0), 1.5: (0, .5, -.7), 2.0: (0, .8, -1.0), 2.6: (0, .3, -.7), T: (0, .5, -.7)}); return k
def handling(name, r, what):
    """On a knee at something before him: gets a grip on it and heaves, leans on it and turns it, or picks loose pieces from the ground and puts them aside."""
    k = dict(name=name, kit='None', elbowL=[.8, -.55, .25], elbowR=[-.8, -.55, .25], spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3), tools={}); k['L'], k['R'] = knelt(); y = .475; per = lambda d: line(d, 'periodic')
    both = lambda s, d: laid(per({t: (v[0]*s, v[1], v[2]) if len(v) == 3 else (v[0]*s, v[1]+v[3]*s, v[2]) for t, v in d.items()}), (-.25*s, -.25, -1), (-.8*s, .45, .1), .7, True)
    if what == 'heave': T = 3.4; d = {0: (.15, .42, -.54), .25: (.15, .39, -.56), .65: (.15, .50, -.38), .85: (.15, .53, -.33), 1.15: (.15, .44, -.50), 1.4: (.16, .40, -.55), 1.8: (.15, .54, -.36), 2.05: (.15, .57, -.31), 2.5: (.17, .42, -.50), 2.9: (.16, .40, -.55), T: (.15, .42, -.54)}; k['trunk'] = per({0: (29, 0, 0), .25: (33, 0, 0), .65: (17, -3, -1), .85: (12, -4, -2), 1.15: (26, 0, 0), 1.4: (32, 0, 0), 1.8: (14, 4, 2), 2.05: (9, 5, 2), 2.5: (28, 0, 0), T: (29, 0, 0)}); k['hips'] = per({0: (0, y, .01), .25: (0, y-.01, .0), .85: (0, y+.012, .05), 1.4: (0, y-.01, .0), 2.05: (0, y+.012, .055), 2.6: (0, y-.005, .01), T: (0, y, .01)})
    if what == 'turn': T = 3.6; d = {0: (.12, .43, -.52, 0), .2: (.12, .43, -.53, .03), .55: (.12, .42, -.53, -.05), .85: (.12, .42, -.53, .04), 1.15: (.12, .42, -.53, -.06), 1.5: (.12, .47, -.50, 0), 1.75: (.11, .34, -.52, 0), 1.95: (.11, .42, -.50, 0), 2.2: (.11, .33, -.52, 0), 2.6: (.13, .45, -.49, 0), 3.0: (.12, .42, -.52, .04), 3.3: (.12, .43, -.52, -.03), T: (.12, .43, -.52, 0)}; k['trunk'] = per({0: (27, 0, 0), .2: (30, 4, 1), .55: (31, -6, -1), .85: (31, 5, 1), 1.15: (31, -7, -1), 1.5: (24, 0, 0), 1.75: (39, 0, 0), 1.95: (32, 0, 0), 2.2: (40, 0, 0), 2.6: (25, 0, 0), 3.0: (30, 4, 1), T: (27, 0, 0)}); k['hips'] = per({0: (0, y, .02), 1.5: (0, y+.008, .03), 1.75: (0, y-.02, -.015), 1.95: (0, y-.005, .01), 2.2: (0, y-.02, -.015), 2.6: (0, y+.005, .03), T: (0, y, .02)})
    if what == 'pick':
        T = 4.0; L = {0: (.14, .30, -.46), .3: (.13, .09, -.54), .5: (.12, .07, -.55), .85: (.16, .24, -.46), 1.2: (.44, .28, -.34), 1.4: (.55, .20, -.28), 1.7: (.34, .30, -.40), 2.0: (.17, .13, -.52), 2.3: (.13, .08, -.56), 2.6: (.14, .16, -.52), 3.0: (.15, .24, -.48), T: (.14, .30, -.46)}; R = {0: (-.14, .28, -.46), .3: (-.12, .09, -.54), .5: (-.10, .07, -.55), .85: (-.04, .24, -.46), 1.2: (.20, .27, -.40), 1.4: (.27, .20, -.36), 1.7: (.02, .24, -.45), 2.0: (-.12, .10, -.55), 2.3: (-.16, .07, -.58), 2.6: (-.32, .20, -.44), 2.85: (-.56, .24, -.24), 3.0: (-.60, .20, -.20), 3.35: (-.34, .30, -.38), T: (-.14, .28, -.46)}
        k['hold'] = dict(L=[(0, laid(per(L), (-.2, -.75, -.7), (-.75, -.25, .3), .7))], R=[(0, laid(per(R), (.2, -.75, -.7), (.75, -.25, .3), .7))]); k['trunk'] = per({0: (34, 0, 0), .4: (46, 0, 0), .85: (38, 6, 2), 1.2: (32, 24, 5), 1.4: (33, 32, 7), 1.7: (36, 14, 3), 2.0: (45, 0, 0), 2.3: (48, -2, 0), 2.6: (38, -14, -3), 2.95: (32, -32, -7), 3.35: (34, -14, -3), T: (34, 0, 0)}); k['hips'] = per({0: (0, y-.005, .02), .4: (0, y-.03, .0), .85: (.01, y-.01, .01), 1.35: (.04, y, .0), 1.7: (.01, y-.01, .01), 2.2: (0, y-.035, .0), 2.95: (-.04, y-.005, .02), T: (0, y-.005, .02)})
    else: k['hold'] = dict(L=[(0, both(1, d))], R=[(0, both(-1, d))])
    k['span'] = T; tr = k['trunk']; k['pelvis'] = lambda t: tr(t)*[.42, .35, .2]-[0, 3, 0]; k['look'] = (lambda t: D([0, .4, -.55])) if what != 'pick' else calm({0: (0, .05, -.55), .8: (.1, .1, -.5), 1.3: (.5, .1, -.3), 1.8: (0, 0, -.6), 2.5: (-.2, .1, -.5), 2.9: (-.6, .1, -.2), 3.5: (0, .05, -.6), T: (0, .05, -.55)}); return k
HANDS = dict(   # at something in front of him, on a knee: how long, his left and right palm, how his fingers and palms lie there (for the left hand), trunk, hips, eyes and which hands are closed
    shove=dict(T=3.8, L={0: (.21, .56, -.58), .35: (.21, .55, -.59), .8: (.21, .55, -.625), 1.25: (.21, .55, -.665), 1.55: (.21, .55, -.67), 1.95: (.21, .56, -.60), 2.35: (.21, .55, -.60), 2.75: (.21, .55, -.65), 3.05: (.21, .55, -.66), 3.45: (.21, .57, -.59)}, fingers=(.22, .42, -.88), normal=(0, -.88, -.45),
        trunk={0: (27, 0, 0), .35: (31, 0, 0), .8: (40, 2, 1), 1.25: (47, 3, 1), 1.55: (47, 2, 1), 1.95: (30, 0, 0), 2.35: (33, -1, 0), 2.75: (44, -3, -1), 3.05: (45, -3, -1), 3.45: (28, 0, 0)}, hips={0: (0, .475, .03), .35: (0, .468, .03), 1.25: (0, .485, -.05), 1.55: (0, .487, -.055), 1.95: (0, .47, .02), 2.35: (0, .468, .02), 2.9: (0, .486, -.05), 3.45: (0, .472, .03)}, look={0: (0, .4, -.7), 1.4: (0, .25, -.8), 2.1: (0, .45, -.7), 3.0: (0, .25, -.8)}),
    tamp=dict(T=3.6, L={0: (.12, .30, -.52), .22: (.11, .13, -.55), .44: (.12, .33, -.50), .70: (.11, .30, -.52), .92: (.10, .12, -.56), 1.14: (.13, .32, -.50), 1.45: (.18, .28, -.50), 1.67: (.20, .12, -.53), 1.9: (.19, .26, -.49), 2.2: (.22, .09, -.52), 2.7: (.05, .085, -.60), 3.05: (.20, .10, -.50), 3.3: (.15, .24, -.50)}, R={0: (-.12, .16, -.54), .22: (-.12, .33, -.50), .47: (-.11, .12, -.55), .70: (-.13, .33, -.50), .92: (-.12, .31, -.51), 1.17: (-.12, .12, -.56), 1.42: (-.16, .32, -.50), 1.67: (-.19, .30, -.50), 1.92: (-.20, .12, -.53), 2.2: (-.20, .22, -.48), 2.7: (-.22, .09, -.50), 3.05: (-.05, .085, -.60), 3.3: (-.13, .20, -.52)}, fingers=(-.12, -.35, -1), normal=(-.12, -1, .2),
        trunk={0: (45, 0, 0), .22: (48, 3, 1), .47: (48, -3, -1), .92: (49, 3, 1), 1.17: (49, -3, -1), 1.67: (50, 5, 2), 1.92: (50, -5, -2), 2.2: (48, 0, 0), 2.7: (52, 2, 1), 3.05: (51, -3, -1)}, hips={0: (0, .45, .02), 1.0: (0, .44, .0), 2.0: (0, .438, .0), 2.8: (0, .432, -.01)}, look={0: (0, .05, -.6), 2.0: (.05, .05, -.6), 2.6: (-.1, .05, -.6)}),
    fit=dict(T=4.4, L={0: (.17, .68, -.52), .5: (.17, .70, -.52), 1.0: (.17, .69, -.52), 2.4: (.17, .69, -.52), 2.75: (.15, .64, -.54), 3.1: (.15, .64, -.54), 3.6: (.17, .69, -.52)}, R={0: (-.14, .64, -.50), .45: (-.10, .74, -.52), .75: (-.08, .77, -.53), .95: (-.12, .74, -.49), 1.15: (-.08, .77, -.53), 1.35: (-.12, .74, -.49), 1.55: (-.08, .77, -.53), 1.95: (-.24, .55, -.42), 2.25: (-.20, .60, -.48), 2.75: (-.14, .64, -.53), 3.1: (-.14, .64, -.53), 3.6: (-.16, .74, -.46)}, fingers=(-.3, .35, -1), normal=(-.85, 0, -.2),
        trunk={0: (22, -3, 0), .5: (20, 0, 0), 1.0: (19, 2, 0), 1.55: (19, 2, 0), 1.95: (29, -10, -4), 2.3: (26, -6, -2), 2.75: (34, 0, 0), 3.1: (35, 0, 0), 3.6: (23, -3, 0)}, hips={0: (0, .485, .02), 1.2: (0, .50, .0), 1.95: (-.01, .475, .02), 2.9: (0, .492, -.03), 3.6: (0, .485, .02)}, look={0: (0, .72, -.7), 1.5: (0, .75, -.7), 2.0: (-.2, .5, -.5), 2.7: (0, .68, -.7)}),
    lash=dict(T=4.6, L={0: (.10, .47, -.52), 1.9: (.10, .47, -.52), 2.15: (.24, .52, -.34), 2.32: (.12, .48, -.48), 2.6: (.27, .54, -.31), 2.85: (.27, .54, -.31), 3.2: (.09, .46, -.52), 3.6: (.06, .44, -.53), 4.0: (.09, .47, -.51)}, R={0: (-.14, .52, -.42), **{.30+i*.10: (-.01+.075*np.cos(a), .47+.004*i, -.51+.075*np.sin(a)) for i, a in enumerate(np.radians(-90-np.arange(0, 15)*90))}, 1.9: (-.10, .50, -.42), 2.15: (-.22, .54, -.34), 2.32: (-.12, .49, -.46), 2.6: (-.25, .56, -.31), 2.85: (-.25, .56, -.31), 3.2: (-.07, .47, -.52), 3.6: (-.05, .45, -.53), 4.0: (-.09, .49, -.49)}, fingers=(-.5, -.1, -.85), normal=(-.7, .1, .6),
        trunk={0: (27, -2, 0), 1.0: (31, 1, 1), 1.9: (30, 0, 0), 2.15: (17, 0, 0), 2.32: (26, 0, 0), 2.6: (12, 0, -1), 2.85: (13, 0, -1), 3.2: (31, 0, 0), 3.6: (34, 1, 1), 4.0: (30, -1, 0)}, hips={0: (0, .47, .01), 1.8: (0, .465, .0), 2.15: (0, .48, .035), 2.32: (0, .47, .01), 2.6: (0, .485, .05), 2.85: (0, .485, .05), 3.3: (0, .465, .0)}, look={0: (0, .45, -.6), 2.6: (0, .5, -.6), 3.6: (0, .43, -.6)}, shut='LR'))
def busied(name, r, what):
    """On a knee at something before him, for the men who build with bare hands: puts his weight against it, beats earth firm, fits something at the height of his chest, lashes it."""
    v = HANDS[what]; T = v['T']; per = lambda d: line({**d, T: d[0]}, 'periodic'); side = lambda s, w: (w[0]*s, *w[1:]); shut = v.get('shut', ''); L = v['L']; R = v.get('R') or {t: side(-1, p) for t, p in L.items()}
    k = dict(name=name, span=T, kit='None', elbowL=[.8, -.55, .25], elbowR=[-.8, -.55, .25], spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3), tools={}); k['L'], k['R'] = knelt(); k['trunk'] = trunk = per(v['trunk']); k['pelvis'] = lambda t: trunk(t)*[.42, .35, .2]-[0, 3, 0]; k['hips'] = per(v['hips']); k['look'] = calm({**v['look'], T: v['look'][0]})
    k['hold'] = {s: [(0, laid(per(d), side(m, v['fingers']), side(m, v['normal']), .7, s in shut))] for s, m, d in (('L', 1, L), ('R', -1, R))}; return k
def mining(name, r, what):
    """On a knee, close over the ground: opens a hole with his hands, sets the thing in it, covers it and presses the earth flat; or feels for one, a hand's breadth at a time."""
    k = dict(name=name, kit='None', elbowL=[.85, -.4, .25], elbowR=[-.85, -.4, .25], spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3), tools={}); k['L'], k['R'] = knelt(); per = lambda d: line(d, 'periodic'); y = .44
    if what == 'open': T = 4.2; L = {0: (.13, .13, -.56), .3: (.10, .05, -.66), .65: (.14, .03, -.50), .9: (.19, .09, -.45), 1.2: (.10, .06, -.66), 1.55: (.15, .03, -.49), 1.8: (.22, .10, -.46), 2.1: (.09, .05, -.64), 2.45: (.24, .04, -.55), 2.7: (.30, .07, -.52), 3.1: (.12, .05, -.62), 3.5: (.10, .03, -.57), 3.8: (.12, .06, -.55), T: (.13, .13, -.56)}; R = {0: (-.13, .12, -.55), .3: (-.10, .05, -.65), .65: (-.14, .03, -.49), .9: (-.19, .09, -.44), 1.2: (-.10, .06, -.65), 1.55: (-.15, .03, -.48), 1.8: (-.22, .10, -.45), 2.1: (-.08, .06, -.60), 2.45: (-.08, .04, -.57), 2.7: (-.07, .05, -.56), 3.1: (-.24, .05, -.56), 3.5: (-.30, .06, -.50), 3.8: (-.20, .09, -.52), T: (-.13, .12, -.55)}; tr = {0: (46, 0, 0), .3: (54, 0, 0), .65: (48, 0, 0), 1.2: (54, 0, 0), 1.55: (47, 0, 0), 2.1: (54, 1, 0), 2.6: (52, 7, 2), 3.1: (53, 0, 0), 3.5: (52, -7, -2), T: (46, 0, 0)}
    if what == 'cover': T = 4.4; L = {0: (.13, .13, -.56), .4: (.10, .12, -.58), .8: (.09, .055, -.59), 1.1: (.09, .05, -.59), 1.4: (.18, .10, -.55), 1.7: (.30, .05, -.60), 2.0: (.13, .04, -.59), 2.3: (.27, .05, -.50), 2.6: (.12, .05, -.57), 2.9: (.10, .10, -.58), 3.1: (.09, .035, -.59), 3.3: (.10, .09, -.58), 3.5: (.09, .035, -.59), 3.9: (.13, .10, -.56), T: (.13, .13, -.56)}; R = {0: (-.13, .12, -.55), .4: (-.10, .12, -.57), .8: (-.09, .055, -.58), 1.1: (-.09, .05, -.58), 1.4: (-.17, .10, -.54), 1.7: (-.28, .05, -.52), 2.0: (-.12, .04, -.57), 2.3: (-.29, .05, -.60), 2.6: (-.12, .05, -.58), 2.9: (-.10, .06, -.56), 3.1: (-.10, .08, -.57), 3.3: (-.09, .035, -.58), 3.5: (-.10, .08, -.57), 3.7: (-.09, .035, -.58), 3.95: (-.13, .09, -.55), T: (-.13, .12, -.55)}; tr = {0: (46, 0, 0), .8: (52, 0, 0), 1.7: (53, 2, 0), 2.3: (52, -3, 0), 3.0: (54, 1, 0), 3.6: (53, -1, 0), T: (46, 0, 0)}
    if what == 'feel':   # a thin rod in his right hand, flat to the ground, pushed in slowly; the left hand rests on the ground beside it
        T = 4.8; R = {0: (-.13, .12, -.55), .4: (-.10, .16, -.50), .9: (-.08, .10, -.58), 1.1: (-.08, .10, -.58), 1.45: (-.10, .16, -.50), 1.9: (-.03, .10, -.59), 2.15: (-.03, .10, -.59), 2.5: (-.05, .16, -.50), 3.0: (.02, .095, -.59), 3.3: (.02, .095, -.59), 3.65: (-.03, .17, -.49), 4.2: (-.12, .14, -.53), T: (-.13, .12, -.55)}; L = {0: (.13, .13, -.56), **{t: (.20, .035, -.57) for t in (.4, .7, 1.4, 2.1, 2.8, 3.3, 3.6)}, 4.1: (.13, .08, -.57), T: (.13, .13, -.56)}; tr = {0: (46, 0, 0), .4: (48, 3, 3), .9: (53, 5, 4), 1.45: (48, 3, 3), 1.9: (53, 7, 4), 2.5: (48, 4, 3), 3.0: (54, 8, 5), 3.65: (47, 4, 3), T: (46, 0, 0)}
    flat = lambda s: ((-.12*s, -.45, -1), (-.15*s, -1, .25)); k['span'] = T; k['trunk'] = trunk = per(tr); k['pelvis'] = lambda t: trunk(t)*[.45, .3, .2]-[0, 3, 0]; k['hips'] = per({0: (0, y, .02), T*.3: (0, y-.015, .0), T*.6: (0, y-.01, .0), T: (0, y, .02)}); k['look'] = lambda t: D([0, 0, -.6])
    k['hold'] = dict(L=[(0, laid(per(L), *flat(1), .7))], R=[(0, laid(per(R), *(flat(-1) if what != 'feel' else ((.25, -.5, -1), (.8, -.35, .3))), .7, what == 'feel'))]); return k

# ---- a wounded man, who lies across in front of him further off than anything he builds: WOUND is how far ahead of him the skin is (Wound in SoldierMotion.cs)
WOUND, SKIN = 1.20, .30
def mending(name, r, what):
    """On a knee, bent far over the wounded man: leans on the wound with both hands; fetches dressing from the bag at his right knee and packs it in; twists a tourniquet tight and tucks its stick away; winds a bandage round and draws it firm; keeps up the pressure and looks about him.
    All of them begin and end with one hand on the other on the wound."""
    z, y = -WOUND, SKIN; k = dict(name=name, kit='None', elbowL=[.85, -.35, .3], elbowR=[-.85, -.35, .3], spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3), tools={}); k['L'], k['R'] = knelt(); per = lambda d: line({**d, T: d[0]}, 'periodic'); soft = lambda d: calm({**d, T: d[0]})
    on, over = (.035, y, z), (-.03, y+.035, z+.015); a, b = lambda dy: (on[0], y+dy, z), lambda dy: (over[0], over[1]+dy, over[2])   # the lower and the upper hand
    fl, nl, fr, nr = (-.55, -.2, -.8), (.0, -1, .15), (.55, -.2, -.8), (0, -1, .15); body = {0: (49, 0, 0)}; hips = {0: (0, 0.49, -0.36)}; look = {0: (0, .2, z)}; F, N = {0: fr}, {0: nr}; FL, NL = {0: fl}, {0: nl}
    if what == 'press':   # three times with his weight behind it
        T = 3.0; L, R = {0: a(0)}, {0: b(0)}
        for i, t in enumerate((.35, 1.2, 2.05)): d = .035+r.uniform(0, .012); L.update({t: a(-d), t+.45: a(-d*.9), t+.68: a(-.008)}); R.update({t: b(-d), t+.45: b(-d*.9), t+.68: b(-.008)}); body.update({t: (54, r.uniform(-2, 2), 0), t+.45: (54, r.uniform(-2, 2), 0), t+.68: (49, 0, 0)}); hips.update({t: (0, 0.505, -0.39), t+.45: (0, 0.505, -0.39), t+.68: (0, 0.49, -0.36)})
        look.update({1.6: (0, .2, z), 1.95: (.45, .25, z), 2.45: (.45, .25, z)})
    if what == 'pack':   # the lower hand stays on it
        T = 3.6; L = {0: a(0), .3: a(-.02), 1.5: a(-.02), 2.0: (.07, y+.01, z), 3.0: (.07, y+.01, z), 3.3: a(0)}; bag = (-.36, .17, -.42)
        R = {0: b(0), .22: (-.13, y+.10, z+.14), .62: (bag[0], .27, bag[2]-.02), .80: bag, 1.0: (bag[0]+.02, .15, bag[2]+.02), 1.25: (bag[0]+.02, .30, bag[2]-.06), 1.70: (-.10, y+.13, z+.10), 1.92: (-.02, y+.0, z), 2.12: (-.02, y+.055, z+.02), 2.30: (-.015, y-.01, z), 2.52: (-.03, y+.055, z+.015), 2.70: (-.02, y-.015, z), 2.95: (-.02, y-.005, z), 3.3: b(.01)}
        F.update({.22: (.4, -.3, -.85), .8: (.1, -.85, -.5), 1.0: (.1, -.85, -.5), 1.7: (.4, -.3, -.85), 1.92: (.35, -.75, -.55), 2.7: (.35, -.75, -.55), 3.2: fr}); N.update({.8: (.75, -.45, .3), 1.0: (.75, -.45, .3), 1.9: (.6, -.65, .3), 2.7: (.6, -.65, .3), 3.2: nr})
        body.update({.3: (47, -4, 0), .8: (43, -20, -7), 1.05: (43, -20, -7), 1.7: (48, -4, 0), 1.95: (52, 0, 0), 2.7: (53, 0, 0), 3.2: (50, 0, 0)}); hips.update({.8: (-0.01, 0.48, -0.3), 1.05: (-0.01, 0.48, -0.3), 1.8: (0, 0.49, -0.36), 2.6: (0, 0.5, -0.38)}); look.update({.35: (0, .2, z), .6: (-.4, .1, -.5), 1.1: (-.4, .1, -.5), 1.5: (0, .2, z)})
    if what == 'twist':   # half a turn at a time: the right hand goes round, lets go, goes back over the top; then he tucks the end in
        T = 3.4; L = {0: a(0), .3: (.06, y+.01, z+.01), 2.5: (.06, y+.01, z+.01), 2.75: (.05, y+.045, z), 3.1: a(.0)}; R = {0: b(0), .3: (-.03, y+.075, z+.05)}; c = (-.015, y+.06, z)
        for i in range(3):
            t = .35+i*.68
            for j in range(5): w = np.radians(60-j*45); R[t+j*.09] = (c[0]-.055*np.cos(w), c[1]+.006*i, c[2]+.065*np.sin(w))
            R[t+.52] = (c[0]-.02, c[1]+.055, c[2]+.03); q = t+.36; body.update({t: (50, -3, 0), q: (52, 4, 2)}); F.update({t: (.55, -.15, -.8), q: (.05, -.3, -.95)}); N.update({t: (.3, -.9, .3), q: (.55, -.8, -.1)})
        R.update({2.5: (c[0]-.01, c[1]+.01, z+.02), 2.8: (.05, y+.05, z+.01), 3.0: (-.02, y+.045, z+.015)}); F[2.6] = fr; N[2.6] = nr; hips.update({1.2: (0, 0.495, -0.375), 2.4: (0, 0.495, -0.375)})
    if what == 'wind':   # over the top with the right, down behind, taken over by the left and drawn towards him
        T = 3.6; L, R = {0: a(0)}, {0: b(0)}
        for i, t in enumerate((.15, 1.75)):
            L.update({t+.15: (.10, y+.0, z+.02), t+.55: (.13, y-.01, z), t+.80: (.10, y+.02, z-.02), t+1.08: (.15, y+.14, z+.16), t+1.28: (.17, y+.16, z+.20), t+1.5: (.06, y+.02, z)}); R.update({t+.15: (-.12, y+.06, z+.10), t+.38: (-.08, y+.15, z+.0), t+.58: (.0, y+.10, z-.05), t+.80: (.03, y+.03, z-.03), t+1.05: (-.06, y+.03, z+.02), t+1.28: (-.05, y+.0, z+.01), t+1.5: (-.03, y+.03, z+.015)})
            body.update({t+.4: (51, 3, 0), t+.8: (53, 2, 0), t+1.25: (45, 7, 3), t+1.5: (49, 0, 0)}); hips.update({t+.7: (0, 0.5, -0.38), t+1.25: (0.01, 0.485, -0.33), t+1.5: (0, 0.49, -0.36)}); F.update({t+.4: (.5, -.45, -.75), t+.8: (.6, -.6, -.5), t+1.3: fr}); N.update({t+.4: (.2, -.85, .5), t+.8: (.3, -.8, .5), t+1.3: nr}); FL.update({t+.8: (-.6, -.4, -.7), t+1.25: (-.5, -.1, -.85), t+1.5: fl}); NL.update({t+.8: (-.2, -.95, .2), t+1.25: (-.7, -.6, .3), t+1.5: nl})
    if what == 'watch':   # his eyes leave it, his hands do not
        T = 3.2; L, R = {0: a(0), .5: a(-.025), 2.6: a(-.025)}, {0: b(0), .5: b(-.025), 2.6: b(-.025)}; body.update({.5: (50, 0, 0), 1.0: (45, 5, 1), 1.4: (45, 5, 1), 1.9: (45, -6, -1), 2.3: (45, -6, -1), 2.8: (50, 0, 0)}); hips.update({.5: (0, 0.495, -0.37), 1.4: (0.005, 0.49, -0.36), 2.2: (-0.005, 0.49, -0.36)})
        look.update({.45: (0, .2, z), .85: (2.2, 1.0, -3.0), 1.35: (2.2, 1.0, -3.0), 1.75: (-2.2, 1.0, -3.0), 2.25: (-2.2, 1.0, -3.0), 2.7: (0, .2, z)})
    k['span'] = T; k['trunk'] = trunk = per(body); k['pelvis'] = lambda t: trunk(t)*[.5, .35, .2]-[0, 2, 0]; k['hips'] = per(hips); k['look'] = soft(look)
    k['hold'] = dict(L=[(0, laid(per(L), soft(FL), soft(NL), .7))], R=[(0, laid(per(R), soft(F), soft(N), .7, what == 'twist'))]); return k

LOW, NEAR = 1.02, .235   # the same man worked on by one who lies: how far ahead of his hips the skin is, and how high where his hands come over the near side of him (Low and SkinLow in SoldierMotion.cs)
def mending_low(name, r, what):
    """The same five, lying beside him with rounds coming in: on his stomach, both elbows on the ground, his hands together on the wound and his head no higher than they need it. The bag lies at his right elbow, which comes up only to reach it."""
    z, y = -LOW, NEAR; per = lambda d: line({**d, T: d[0]}, 'periodic'); soft = lambda d: calm({**d, T: d[0]}); a, b = lambda dy: (.03, y+dy, z-dy*.6), lambda dy: (-.03, y+.03+dy, z+.012-dy*.6)
    fl, nl, fr, nr = (-.42, .34, -.84), (-.22, -.84, -.5), (.42, .34, -.84), (.22, -.84, -.5); lies, pel, look = {0: (74, 0, 0)}, {0: (90, 0, 0)}, {0: (0, .2, z-.1)}; F, N, FL, NL = {0: fr}, {0: nr}, {0: fl}, {0: nl}; up = dict(L={0: 0.}, R={0: 0.})
    if what == 'press':   # his chest goes down behind his hands
        T = 3.0; L, R = {0: a(0)}, {0: b(0)}
        for t in (.35, 1.2, 2.05): d = .024+r.uniform(0, .008); w = r.uniform(-2, 2); L.update({t: a(-d), t+.45: a(-d*.9), t+.68: a(-.004)}); R.update({t: b(-d), t+.45: b(-d*.9), t+.68: b(-.004)}); lies.update({t: (77, w, w), t+.45: (77, w, w), t+.68: (74, 0, 0)})
        look.update({1.6: (0, .2, z-.1), 1.95: (.7, .3, z-.3), 2.45: (.7, .3, z-.3)})
    if what == 'pack':   # the lower hand stays on it
        T = 3.6; bag = (-.47, .13, -.80); L = {0: a(0), .3: a(-.012), 1.6: a(-.012), 2.0: (.07, y-.01, z), 3.0: (.07, y-.01, z), 3.3: a(0)}
        R = {0: b(0), .25: (-.13, y+.02, z+.09), .62: (bag[0]+.03, .20, bag[2]-.05), .82: bag, 1.02: (bag[0]-.01, .12, bag[2]+.02), 1.28: (bag[0]+.05, .22, bag[2]-.06), 1.72: (-.10, y+.07, z+.06), 1.94: (-.02, y+.0, z), 2.14: (-.02, y+.05, z+.02), 2.32: (-.015, y-.008, z), 2.54: (-.03, y+.05, z+.015), 2.72: (-.02, y-.012, z), 2.95: (-.02, y-.004, z), 3.3: b(.008)}
        F.update({.25: (.2, .1, -.95), .82: (-.35, -.5, -.8), 1.02: (-.35, -.5, -.8), 1.72: (.3, .1, -.95), 1.94: (.35, -.1, -.9), 2.72: (.35, -.1, -.9), 3.2: fr}); N.update({.82: (.1, -.85, .45), 1.02: (.1, -.85, .45), 1.94: (.15, -.95, -.15), 2.72: (.15, -.95, -.15), 3.2: nr}); up['R'].update({.15: 0., .6: .06, 1.3: .06, 1.85: 0.})
        lies.update({.3: (74, -3, -3), .82: (73, -9, -13), 1.05: (73, -9, -13), 1.72: (74, -2, -3), 1.95: (76, 0, 0), 2.72: (76, 0, 0), 3.2: (75, 0, 0)}); pel.update({.82: (90, -1, -5), 1.05: (90, -1, -5), 1.8: (90, 0, 0)}); look.update({.35: (0, .2, z-.1), .62: (-.6, .1, -.95), 1.1: (-.6, .1, -.95), 1.5: (0, .2, z-.1)})
    if what == 'twist':   # half a turn at a time, then he tucks the end in
        T = 3.4; L = {0: a(0), .3: (.06, y+.0, z+.01), 2.5: (.06, y+.0, z+.01), 2.75: (.05, y+.03, z), 3.1: a(.0)}; R = {0: b(0), .3: (-.03, y+.06, z+.05)}; c = (-.015, y+.045, z)
        for i in range(3):
            t = .35+i*.68
            for j in range(5): w = np.radians(60-j*45); R[t+j*.09] = (c[0]-.05*np.cos(w), c[1]+.005*i, c[2]+.055*np.sin(w))
            R[t+.52] = (c[0]-.02, c[1]+.045, c[2]+.03); q = t+.36; lies.update({t: (74, -2, -2), q: (76, 2, 2)}); F.update({t: (.45, .15, -.88), q: (.05, .05, -1)}); N.update({t: (.2, -.95, .1), q: (.45, -.88, -.1)})
        R.update({2.5: (c[0]-.01, c[1]+.01, z+.02), 2.8: (.03, y+.04, z+.01), 3.0: (-.02, y+.035, z+.015)}); F[2.6] = fr; N[2.6] = nr
    if what == 'wind':   # over the top with the right, down behind, taken over by the left and drawn towards him
        T = 3.6; L, R = {0: a(0)}, {0: b(0)}
        for t in (.15, 1.75):
            L.update({t+.15: (.10, y-.02, z+.02), t+.55: (.13, y-.02, z), t+.80: (.10, y+.01, z-.02), t+1.08: (.15, y+.05, z+.09), t+1.28: (.17, y+.06, z+.12), t+1.5: (.06, y+.0, z)}); R.update({t+.15: (-.12, y+.03, z+.07), t+.38: (-.08, y+.10, z+.01), t+.58: (.0, y+.08, z-.03), t+.80: (.02, y+.03, z-.02), t+1.05: (-.06, y+.02, z+.02), t+1.28: (-.05, y+.0, z+.01), t+1.5: (-.03, y+.03, z+.012)})
            lies.update({t+.4: (74, 2, 2), t+.8: (76, 1, 1), t+1.25: (72, 5, 6), t+1.5: (74, 0, 0)}); pel.update({t+.8: (90, 0, 0), t+1.25: (90, 1, 3), t+1.5: (90, 0, 0)}); F.update({t+.4: (.5, .1, -.85), t+.8: (.55, .0, -.8), t+1.3: fr}); N.update({t+.4: (.1, -.95, -.1), t+.8: (.2, -.95, -.1), t+1.3: nr}); FL.update({t+.8: (-.5, .0, -.85), t+1.25: (-.45, .15, -.85), t+1.5: fl}); NL.update({t+.8: (-.1, -.98, -.1), t+1.25: (-.5, -.8, .0), t+1.5: nl})
    if what == 'watch':   # his eyes leave it, his hands do not
        T = 3.2; L, R = {0: a(0), .5: a(-.016), 2.6: a(-.016)}, {0: b(0), .5: b(-.016), 2.6: b(-.016)}; lies.update({.5: (75, 0, 0), 1.0: (72, 4, 3), 1.4: (72, 4, 3), 1.9: (72, -4, -3), 2.3: (72, -4, -3), 2.8: (75, 0, 0)}); look.update({.45: (0, .2, z-.1), .85: (2.2, .7, -3.0), 1.35: (2.2, .7, -3.0), 1.75: (-2.2, .7, -3.0), 2.25: (-2.2, .7, -3.0), 2.7: (0, .2, z-.1)})
    n = int(round(T*FPS))+LEAD+TAIL; t = (np.arange(n)-LEAD)/FPS; u = t % T; on = lambda f: D([np.atleast_1d(f(x)) for x in u], float); trunk, pelvis = on(per(lies)), on(per(pel)); K = dict(t=u, hips=np.stack([-.012*trunk[:, 2]/20, .094+.028*np.clip(np.abs(trunk[:, 2])/20, 0, 2), 0*u], -1), trunk=trunk, pelvis=pelvis, look=on(soft(look)), held=np.zeros((n, 4), bool), tools={}); K['as'] = lain
    k = dict(name=name, span=T, kit='None', hold=dict(L=[(0, laid(per(L), soft(FL), soft(NL)))], R=[(0, laid(per(R), soft(F), soft(N), .6, what == 'twist'))])); bow = np.zeros((n, 4)); rises = {s: on(soft(up[s])) for s in 'LR'}
    for s, side in (('L', 1), ('R', -1)): ankle, turn = SPREAD[0 if s == 'L' else 1]; K['foot'+s] = (np.broadcast_to(D(ankle), (n, 3)), np.broadcast_to(turn, (n, 4))); K['toe'+s] = K['foot'+s][1]; K['knee'+s] = K['elbow'+s] = np.broadcast_to(D([side, -.25, .1]), (n, 3)); K['hand'+s] = k['hold'][s][0][1](K, s, 0*u)
    for _ in range(4):   # knees and elbows on the ground
        P, Q, far = bodies(K, bow)
        for s, side in (('L', 1), ('R', -1)): K['knee'+s] = low(P[:, I['Leg'+s]], K['foot'+s][0], rig.leg, rig.shin, D([side, 0, 0]), .050); palm, H = K['hand'+s]; K['elbow'+s] = low(P[:, I['Arm'+s]], palm-qrot(H, D([0, PALM, 0])), rig.arm, rig.forearm, D([side, 0, 0]), .045+rises[s])
    if __name__ != 'bake':
        P, Q, far = bodies(K, bow); k['tells'] = {s: dict(arm=(far['arm'+s].min().round(3), far['arm'+s].max().round(3)), elbow=(P[:, I['Forearm'+s], 1].min().round(3), P[:, I['Forearm'+s], 1].max().round(3)), slides=np.ptp(P[:, I['Forearm'+s]], axis=0).round(2).tolist(), wrist=[(np.degrees(v.min()).round(), np.degrees(v.max()).round()) for v in wrists(Q, s)], hand=np.linalg.norm(P[:, I['Hand'+s]]+qrot(Q[:, I['Hand'+s]], D([0, PALM, 0]))-K['hand'+s][0], axis=-1).max().round(3)) for s in 'LR'}; k['tells']['head'] = P[:, I['Head'], 1].max().round(2)
    k['made'] = (K, P, Q); return k

def aside(name, r):
    """How a wounded man lies while he is worked on: rolled on to his left side towards whoever helps him, leaning back a little on the rucksack behind him. The leg under him is out straight, the other lies in front of it, the arm under him is flung out past his head, the other rests along his side, so that his chest is free. One still pose, made for his right side as well."""
    n = int(round(.5*FPS))+LEAD+TAIL; fill = lambda v: np.broadcast_to(D(v, float), (n, len(v))); down, back = about([0, 0, 1.], -np.pi/2), about([1., 0, 0], np.radians(14)); K = dict(t=(np.arange(n)-LEAD)/FPS, hips=fill((0, .25, 0)), trunk=fill((6, 0, 0)), pelvis=fill((2, 0, 0)), look=fill((.5, .25, -9)), held=np.zeros((n, 4), bool), tools={})
    K['as'] = lambda v: qmul(qmul(back, down), euler(*v.T)); sole = lambda ahead, up: boot(ahead, up)
    K['footL'] = (fill((-.80, .075, .07)), fill(sole((-.60, 0, -.80), (.80, 0, -.60)))); K['footR'] = (fill((-.66, .085, -.13)), fill(sole((-.70, -.10, -.70), (.70, .10, -.70)))); K['kneeL'] = fill((0, 0, -1.)); K['kneeR'] = fill((.1, -.6, -1.))
    for s in 'LR': K['toe'+s] = K['foot'+s][1]
    K['handL'] = (fill((.97, .05, -.24)), open_hand('L', fill((.85, 0, -.5)), fill((0, 1., 0)))); K['handR'] = (fill((-.10, .46, -.04)), open_hand('R', fill((-1., -.1, -.2)), fill((0, -1., -.2)))); K['elbowL'] = fill((0, -.2, -1.)); K['elbowR'] = fill((0, .3, 1.))
    P, Q, far = bodies(K, np.zeros((n, 4))); chest = Q[:, I['Chest']]; Q[:, I['Neck']] = qmul(chest, fill(euler(D([10.]), D([0.]), D([-6.]))[0])); P[:, I['Head']] = P[:, I['Neck']]+qrot(Q[:, I['Neck']], rig.offset[I['Head']]); Q[:, I['Head']] = qmul(chest, fill(euler(D([22.]), D([0.]), D([-14.]))[0]))
    k = dict(name=name, span=.5, kit='None', hold=dict(L=[(0, laid((0, 0, 0), (0, 1, 0), (0, 0, 1)))], R=[(0, laid((0, 0, 0), (0, 1, 0), (0, 0, 1)))]), over=(0, 0, 0, n-3), tells={s: dict(arm=far['arm'+s].max().round(3), leg=far['leg'+s].max().round(3)) for s in 'LR'}); k['tells'].update({b: P[0, I[b]].round(2).tolist() for b in ('Chest', 'Neck', 'Head', 'ArmL', 'ForearmL', 'ArmR', 'ForearmR', 'ShinL', 'ShinR')})
    k['made'] = (K, P, Q); return k

# ---- the wrench
def spanner(way):
    """The nut, how far the handle stands over (+) or under (-) the level to his right, and how far off the nut it is. The nut turns about the way he faces."""
    def f(t): x, y, z, over, off = way(t); a = np.radians(over); up = D([np.cos(a), -np.sin(a), 0]); return D([x, y, z+off])-up*.30, up, D([0, 0, -1.])
    return f
PLATE, BOLT = .525, .05   # how far ahead of him the hull stands (Plate in SoldierMotion.cs), and how far the bolt's head stands out from it, so that his knuckles clear it
def wrenching(name, r, low, pulls=3):
    """Pulls the handle down with his weight behind it, lifts the jaw off, takes a new bite; his other hand is flat against the hull."""
    X, H = (.06, .50) if low else (.05, 1.08); Z = BOLT-PLATE; turn, body, t = {0: (X, H, Z, 34, .0)}, {n: {} for n in ('hips', 'trunk', 'pelvis')}, 0.; k = dict(name=name, kit='Wrench', elbowL=[.8, -.5, .2], elbowR=[-.75, -.6, .2]); k['L'], k['R'] = knelt() if low else FEET()
    if low: k.update(spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3))
    y, l = (.475, 20) if low else (.915, 17); S = lambda t, u: (body['hips'].__setitem__(t, (.02*u-.01, y+.018-.045*u, .045-.05*u)), body['trunk'].__setitem__(t, (l-4+13*u, -10+12*u, -3+9*u)), body['pelvis'].__setitem__(t, ((l-4+13*u)*.4, -8+5*u, 0))); S(0, .15)
    for i in range(pulls):
        a, b = r.uniform(.14, .22), r.uniform(.85, 1.0); turn.update({t+a: (X, H, Z, 36, 0), t+a+.18: (X, H, Z, 24, 0), t+b-.16: (X, H, Z, -34+r.uniform(-5, 5), 0), t+b: (X, H, Z, -46+r.uniform(-4, 4), 0)}); S(t+a, .0); S(t+a+.2, .45); S(t+b, 1.); t += b; turn.update({t+.12: (X, H, Z, -44, .0), t+.24: (X, H, Z, -36, .035), t+.52: (X, H, Z, 30, .035), t+.66: (X, H, Z, 35, 0)}); S(t+.35, .5); t += .7
    T = round((t+.1)*FPS)/FPS; turn[T] = turn[0]; S(T, .15); k.update(span=T, tools=dict(Wrench=spanner(calm(turn))), hold=dict(R=[(0, grip('Wrench', 0, True, 'z'))], L=[(0, laid((X+.23, H+(.16 if low else .14), -PLATE), (-.2, .9, -.35), (0, .1, -1), .5))]), look=lambda t: D([X, H, Z])); k.update({n: line(v, 'periodic') for n, v in body.items()}); return k

PULL, HEFT, REACH = 430., 230., .66   # what a man of 110 kg takes to slide over dry ground with his shoulders lifted (N), how much of him hangs in the two fists (N), and how far ahead of his hips they are
LAID = 1.35   # s it takes a man to come down from another's shoulders (Evacuation.Sample)
LIFT, SETOFF = 1.5, .34   # s from the first hold until the game lets him go (Person.LiftTicks), and from there to his full pace (Laws.FootVelocity)
def towing(name, r, low, eyes, steps):
    """A man who lies on his back is taken by the shoulder straps, lifted and pulled along backwards: down to him on both feet or far down between them (low), both fists in the straps, up with a straight back until the shoulders are clear of the ground, then backwards with the hips low and behind the heels, arms long and quick short steps. He gets under way as fast as the game does (one who starts slower plays it slower) and keeps going to the end: a drag stops with another movement."""
    j = lambda a: r.uniform(-a, a); fine = np.arange(-1, LIFT+steps*.45+4, 1/240); v = 1.45*eased(fine, LIFT-.08, LIFT+SETOFF); s = np.cumsum(v)/240; s -= np.interp(0, fine, s); way = lambda t: float(np.interp(t, fine, s))
    beat = .35*(1.45/np.maximum(v, .45))**.45; pace = np.where(fine < LIFT, 0, np.cumsum(np.where(fine < LIFT, 0, 1/beat))/240); step = lambda t: float(np.interp(t, fine, beat)); speeds = np.gradient(v, fine); gains = lambda t: float(np.interp(t, fine, speeds))
    lands = [float(np.interp(i+.85, pace, fine))+j(.012) for i in range(steps+3)]; T = lands[steps-1]; up = lambda t: min(.29, .82*step(t))   # one boot after the other, three more than are seen; how long one is in the air
    back = r.integers(2); wide, near, far = (.17, .10, -.46) if low else (.18, -.07, -.35); spots = {f: [(-9, 0., D([1, -1])[f]*wide, near if f == back else far, D([-1, 1])[f]*14)] for f in (0, 1)}
    pitch = {f: {-9: 0, 0: -6 if f == back else 0, .38: (-46 if low else -20) if f == back else (0 if low else -8), .70: (-46 if low else -20) if f == back else (0 if low else -8), 1.25: 0} for f in (0, 1)}; air = {0: {}, 1: {}}
    for i, t in enumerate(lands[:-2]):
        f = (back+1+i) % 2; side = 1 if f == 0 else -1; off = t-up(t); end = lands[i+2]-up(lands[i+2]); mid = (t+min(end, t+1.25*step(t)))/2; a = spots[f][-1]; spots[f][-1] = (a[0], off, *a[2:]); x, z, w = side*(.15+j(.02)), way(mid)-.26-.04*gains(mid)+j(.02), -side*(13+j(5))
        spots[f].append((t, end, x, z, w)); pitch[f].update({off-.10: 0, off: 12, (off+t)/2: -8, t: -20, t+.07: 0}); m = (a[3]+z)/2; air[f][(off+t)/2] = (side*(.155+j(.01)), ANKLE+.075+j(.012), m)
    for f in (0, 1): pitch[f][99] = 0
    # his fists: out to the straps, in them, and up with them
    high = calm({-1: .66, 0: .60, .40: .27, .64: .27, 1.05: .40, 1.36: .50, T+2: .50}); ahead = calm({-1: -.40, 0: -.46, .40: -.70, .64: -.70, 1.36: -REACH, T+2: -REACH}); apart = calm({-1: .21, .40: .168, T+2: .168}); place = lambda side: (lambda t: D([side*float(apart(t)[0]), float(high(t)[0]), way(t)+float(ahead(t)[0])]))
    hold = {s: [(0, laid(place(side), (-side*.12, -.80, -.58), (0, -.60, .80), .5)), (.36, laid(place(side), (-side*.12, -.80, -.58), (0, -.60, .80), .5, True))] for s, side in (('L', 1), ('R', -1))}
    k = dict(name=name, span=round(T*FPS)/FPS, kit=None, way=way, hold=hold, elbowL=[.55, -.1, .7], elbowR=[-.55, -.1, .7]); k['L'], k['R'] = (Boot(*spots[f], air=air[f], pitch=pitch[f]) for f in (0, 1))
    sway, turn, lean = {-1: 0, 0: 0, 1.2: 0}, {-1: 0, 0: 0, 1.2: 0}, {-1: 0, 0: 0, 1.2: 0, LIFT-.05: 1.}
    for i, t in enumerate(lands): side = 1 if (back+1+i) % 2 == 0 else -1; sway[t+.5*step(t)] = .024*side; turn[t] = 7*side; lean[t] = -.6; lean[t+.5*step(t)] = .6
    sway, turn, lean = line(sway), line(turn), line(lean); f0 = lambda t, q: float(q(t)[0]); deep = .47 if low else .43
    tall = calm({-1: .80, 0: .70, .40: deep, .64: deep, 1.05: .60, 1.36: .70, LIFT+.4: .69, T+2: .69}); out = calm({-1: 0, .40: -.02 if low else .04, .64: .01 if low else .06, 1.30: .08, LIFT+.1: .10, LIFT+1.2: .08, LIFT+2.2: .05, T+2: .05}); bent = calm({-1: 34, 0: 38, .40: 47, .64: 46, 1.05: 50, 1.36: 46, LIFT+.4: 44, T+2: 44}); tucked = calm({-1: 16, 0: 18, .40: 14, .64: 14, 1.05: 24, 1.36: 24, T+2: 23})
    k['hips'] = lambda t: D([f0(t, sway), f0(t, tall)-.010*f0(t, lean), way(t)+f0(t, out)]); k['trunk'] = lambda t: D([f0(t, bent)+2.0*f0(t, lean), .25*f0(t, turn), 0]); k['pelvis'] = lambda t: D([f0(t, tucked)+1.*f0(t, lean), f0(t, turn), 0])
    k['pull'] = [lambda t: PULL*float(eased(t, .9, LIFT)), lambda t: float(calm({-1: 0, .60: 0, .80: 1.6*HEFT, 1.1: 1.6*HEFT, LIFT: HEFT, T+2: HEFT})(t)[0])]
    his, foe, behind = (lambda t: D([0, .20+.14*float(eased(t, .6, 1.4)), way(t)-REACH-.12])), (lambda t: D([.8, 1.2, way(t)-7])), (lambda t, side: D([side*2.2, .9, way(t)+.9])); marks = calm({-1: 0, **{t: v for a, b, v in eyes for t, v in ((a, 0), (a+.28, v), (b-.28, v), (b, 0))}, T+2: 0})   # 1 the way he goes, over his left shoulder; -1 over his right; 2 what is in front
    def look(t): m = float(marks(t)[0]); return his(t)+(foe(t)-his(t))*(m-1) if m > 1 else his(t)*(1-abs(m))+behind(t, np.sign(m) or 1)*abs(m)
    k['look'] = look; return k

GRASP, HAUL = 1., 1.45/1.25   # s from facing the cab until he sets off backwards, and his pace from there (Person.Pulled)
def unloading(name, r, first, eyes, steps):
    """A man who cannot climb out of a cab is taken under the arms from behind and pulled out backwards. He stands close to the door, one boot ahead (first: which one), leans in with both arms up and gets hold, sits back into it with long arms, and goes backwards with short steps. While the other man slides off the sill and comes down he goes down with him: his back bends, his hips sink, his fists end at the height at which a man is dragged. How high the cab is the game sees to with his arms."""
    j = lambda a: r.uniform(-a, a); fine = np.arange(-1, GRASP+steps*.4+4, 1/240); v = np.interp(fine, [-1, GRASP, GRASP+.5, 2.5, 2.9], [0, 0, HAUL, HAUL, 1.45]); s = np.cumsum(v)/240; way = lambda t: float(np.interp(t, fine, s))
    beat = .35*(1.45/np.maximum(v, .7))**.45; pace = np.where(fine < GRASP-.12, 0, np.cumsum(np.where(fine < GRASP-.12, 0, 1/beat))/240); step = lambda t: float(np.interp(t, fine, beat)); gains = lambda t: float(np.interp(t, fine, np.gradient(v, fine)))
    lands = [float(np.interp(i+.85, pace, fine))+j(.012) for i in range(steps+3)]; T = lands[steps-1]; up = lambda t: min(.27, .8*step(t))
    spots = {f: [(-9, 0., D([1, -1])[f]*.15, -.17 if f == first else .09, D([-1, 1])[f]*12)] for f in (0, 1)}; pitch = {f: {-9: 0, 0: 0, .45: 0 if f == first else -14, .85: 0 if f == first else -14, 1.02: 0} for f in (0, 1)}; air = {0: {}, 1: {}}
    for i, t in enumerate(lands[:-2]):
        f = (first+i) % 2; side = 1 if f == 0 else -1; off = t-up(t); end = lands[i+2]-up(lands[i+2]); mid = (t+min(end, t+1.25*step(t)))/2; a = spots[f][-1]; spots[f][-1] = (a[0], off, *a[2:]); x, z, w = side*(.15+j(.02)), way(mid)+.02*(1-min(1, i/4))-.26*min(1, i/4)-.04*gains(mid)+j(.02), -side*(13+j(5))
        spots[f].append((t, end, x, z, w)); pitch[f].update({off-.10: 0, off: 10, (off+t)/2: -8, t: -20, t+.07: 0}); m = (a[3]+z)/2; air[f][(off+t)/2] = (side*(.155+j(.01)), ANKLE+.07+j(.012), m)
    for f in (0, 1): pitch[f][99] = 0
    # his fists: up into the cab, shut under the man's arms, back against his chest, and down with the load
    high = calm({-1: .95, 0: .98, .30: 1.24, .58: 1.42, .86: 1.42, 1.10: 1.38, 1.55: 1.26, 2.0: .92, 2.5: .58, 2.8: .50, T+2: .50}); ahead = calm({-1: -.24, 0: -.28, .30: -.46, .58: -.66, .86: -.64, 1.10: -.56, 1.6: -.52, 2.1: -.58, 2.6: -REACH, T+2: -REACH}); apart = calm({-1: .23, 0: .22, .5: .185, .7: .168, T+2: .168}); lies = lambda t: float(eased(t, 1.5, 2.6))
    place = lambda side: (lambda t: D([side*float(apart(t)[0]), float(high(t)[0]), way(t)+float(ahead(t)[0])])); fingers = lambda side: (lambda t: D([-side*.12, .22, -1.])*(1-lies(t))+D([-side*.12, -.80, -.58])*lies(t)); palm = lambda side: (lambda t: D([-side*.55, .75, .10])*(1-lies(t))+D([0, -.60, .80])*lies(t))
    hold = {n: [(0, laid(place(side), fingers(side), palm(side), .6)), (.62, laid(place(side), fingers(side), palm(side), .6, True))] for n, side in (('L', 1), ('R', -1))}
    k = dict(name=name, span=round(T*FPS)/FPS, kit=None, way=way, hold=hold, elbowL=[.6, -.5, .4], elbowR=[-.6, -.5, .4]); k['L'], k['R'] = (Boot(*spots[f], air=air[f], pitch=pitch[f]) for f in (0, 1))
    sway, turn, lean = {-1: 0, 0: 0, .9: 0}, {-1: 0, 0: 0, .9: 0}, {-1: 0, 0: 0, .9: 0}
    for i, t in enumerate(lands): side = 1 if (first+i) % 2 == 0 else -1; sway[t+.5*step(t)] = .024*side; turn[t] = 6*side; lean[t] = -.6; lean[t+.5*step(t)] = .6
    sway, turn, lean = line(sway), line(turn), line(lean); f0 = lambda t, q: float(q(t)[0])
    tall = calm({-1: .92, 0: .915, .30: .90, .60: .885, .90: .84, 1.15: .80, 1.6: .81, 2.0: .77, 2.5: .71, 2.8: .69, T+2: .69}); out = calm({-1: -.02, 0: -.03, .30: -.07, .60: -.12, .85: -.02, 1.10: .10, 1.5: .11, 2.2: .09, T+2: .05}); bent = calm({-1: 4, 0: 8, .30: 16, .60: 21, .90: 9, 1.15: 1, 1.55: 9, 2.0: 27, 2.5: 41, 2.8: 44, T+2: 44}); tucked = calm({-1: 2, 0: 4, .60: 9, 1.0: 3, 1.5: 4, 2.0: 13, 2.6: 22, T+2: 23})
    k['hips'] = lambda t: D([f0(t, sway), f0(t, tall)-.010*f0(t, lean), way(t)+f0(t, out)]); k['trunk'] = lambda t: D([f0(t, bent)+2.0*f0(t, lean), .25*f0(t, turn), 0]); k['pelvis'] = lambda t: D([f0(t, tucked)+1.*f0(t, lean), f0(t, turn), 0])
    k['pull'] = [lambda t: PULL*float(eased(t, .8, 1.15)), lambda t: float(calm({-1: 0, .80: 0, 1.1: .5*HEFT, 1.6: 1.3*HEFT, 2.4: 1.2*HEFT, 2.8: HEFT, T+2: HEFT})(t)[0])]
    his, behind = (lambda t: place(1)(t)*[0, 1, 1]+D([0, .10*(1-lies(t))-.12*lies(t), -.14])), (lambda t, side: D([side*2.2, .9, way(t)+.9])); marks = calm({-1: 0, **{t: v for a, b, v in eyes for t, v in ((a, 0), (a+.28, v), (b-.28, v), (b, 0))}, T+2: 0})   # as in towing
    def look(t): m = float(marks(t)[0]); return his(t)*(1-abs(m))+behind(t, np.sign(m) or 1)*abs(m)
    k['look'] = look; return k

def hoisting(name, r, kneels):
    """A man who cannot walk goes across his shoulders. He goes down to him, on both feet or on his right knee, gets hold of a wrist and a leg, works his shoulders in underneath with his back bent low, and stands up with his legs: hips first, then the back. One short step brings his boots under the weight. The game draws the other man on to his shoulders in the same second and a half, so they are lowest while he comes in."""
    j = lambda a: r.uniform(-a, a); T, end = 2.1, LIFT; L, R = (.17, -.20), (-.19, .22) if kneels else (-.21, .10); up, down = 1.04+j(.02), 1.33+j(.02)
    k = dict(name=name, span=T, kit=None, way=lambda t: 0., over=(LEAD, LEAD+3, LEAD+13, LEAD+45), elbowL=[.8, -.45, .1], elbowR=[-.8, -.45, .1])
    k['L'] = Boot((-9, 99, *L, 10), pitch={-9: 0, .25: 0, .50: 0, 99: 0}); k['R'] = Boot((-9, up, *R, -22), (down, 99, -.17, .02, -16), air={(up+down)/2: (-.18, ANKLE+.07, .10)}, pitch={-9: 0, .06: 0, .42: -48 if kneels else -24, .86: -48 if kneels else -24, up-.02: -16, (up+down)/2: 6, down: 0, 99: 0})
    deep = .44 if kneels else .47; tall = {-9: .90, 0: .86, .38: deep+.05, .62: deep, .82: deep+.015, 1.02: .60, 1.22: .765, 1.42: .855, 1.56: .845, 1.80: .875, 99: .88}; back = {-9: .0, 0: .02, .38: .06, .62: .02, .82: -.03, 1.02: .0, 1.22: .05, 1.42: .04, 1.80: .02, 99: .02}; side = {-9: 0, .40: .01, .62: -.02, .82: -.02, 1.18: .045, 1.42: .0, 99: 0}
    h, b, w = calm(tall), calm(back), calm(side); k['hips'] = lambda t: D([float(w(t)[0]), float(h(t)[0]), float(b(t)[0])])
    k['trunk'] = calm({-9: (22, 0, 0), 0: (30, 0, 0), .38: (55, 4, -2), .62: (66, 8, -5), .82: (68, 6, -4), 1.02: (62, 2, 0), 1.22: (46, 0, 3), 1.42: (30, -2, 1), 1.56: (27, 0, 0), 1.80: (22, 0, 0), 99: (22, 0, 0)}); k['pelvis'] = calm({-9: (8, 0, 0), 0: (14, 0, 0), .38: (28, 2, 0), .62: (38, 4, 0), .82: (42, 3, 0), 1.02: (38, 0, 2), 1.22: (27, 0, 4), 1.42: (16, 0, 1), 1.80: (12, 0, 0), 99: (12, 0, 0)})
    hand = dict(L=calm({-9: (.24, .72, -.36), 0: (.22, .58, -.48), .36: (.18, .26, -.66), .60: (.17, .27, -.64), .84: (.20, .40, -.56), 1.10: (.19, .70, -.50), 1.40: (.17, .98, -.40), 1.70: (.16, 1.04, -.36), 99: (.16, 1.04, -.36)}), R=calm({-9: (-.24, .72, -.36), 0: (-.24, .58, -.46), .40: (-.22, .24, -.62), .62: (-.23, .28, -.60), .84: (-.26, .42, -.52), 1.10: (-.25, .70, -.46), 1.40: (-.22, .96, -.38), 1.70: (-.21, 1.02, -.34), 99: (-.21, 1.02, -.34)}))
    k['hold'] = {s: [(0, laid(hand[s], calm({0: (0, -.75, -.66), .5: (0, -.7, -.7), 1.1: (0, -.2, -.98), 1.5: (0, .35, -.94), 99: (0, .35, -.94)}), (-x, -.35, .2), .5)), (.36, laid(hand[s], calm({0: (0, -.75, -.66), .5: (0, -.7, -.7), 1.1: (0, -.2, -.98), 1.5: (0, .35, -.94), 99: (0, .35, -.94)}), (-x, -.35, .2), .5, True))] for s, x in (('L', 1), ('R', -1))}
    if kneels: k.update(kneeR=(-.12, -1, -.3))
    k['look'] = calm({-9: (0, .25, -.8), 0: (0, .18, -.75), .45: (-.05, .15, -.7), .80: (0, .2, -1.6), 1.15: (0, .8, -3), 1.5: (0, 1.35, -6), 99: (0, 1.35, -6)}); k['pull'] = [lambda t: 0., lambda t: 0.]; return k

def lowering(name, r, waits):
    """He lets a man down from his shoulders: half a step back and on to that knee with his back straight, the shoulders tipped to the side so that the weight slides off behind him, one hand on the man until he lies, and his eyes on him all the way. Waits: he steadies himself on both feet first and is slower down. The game takes LAID to draw the man from the shoulders to the ground."""
    j = lambda a: r.uniform(-a, a); w = .14 if waits else 0; T = 1.85+w; down = .60+w; back = .16+j(.015)
    k = dict(name=name, span=T, kit=None, way=lambda t: 0., over=(LEAD, LEAD+3, LEAD+int(round(LAID*FPS)), LEAD+int(round(T*FPS))), elbowL=[.8, -.45, .1], elbowR=[-.8, -.45, .1], spot=dict(R=(-.15, back)), kneeR=(-.12, -1, -.3))
    knee = on_knee(-.15, back, 8); _, _, kx, kz, kh = knee.stands[0]; k['L'] = Boot((-9, 99, .17, -.24, 8)); k['R'] = Boot((-9, .06+w, -.17, -.02, -14), (down-.12, 99, kx, kz, kh), air={(down+w-.06)/2: (-.17, ANKLE+.06, (kz-.02)/2)}, pitch={-9: 0, .05+w: 0, .14+w: -24, down-.12: -52, down+.03: -68, 99: -68})
    e = lambda d: calm({(t if t <= 0 else t*1.25+w): v for t, v in d.items()})
    h, b, a = e({-9: .875, 0: .875, .10: .855, .46: .56, .66: .49, .95: .475, 1.30: .50, 99: .505}), e({-9: .02, 0: .02, .46: -.02, .66: -.04, 1.0: .0, 1.30: -.03, 99: -.03}), e({-9: 0, .46: .0, .85: .03, 1.05: .03, 1.40: 0, 99: 0}); k['hips'] = lambda t: D([float(a(t)[0]), float(h(t)[0]), float(b(t)[0])])
    k['trunk'] = e({-9: (22, 0, 0), 0: (22, 0, 0), .20: (27, 0, 0), .50: (36, -3, -2), .74: (32, -14, -11), 1.0: (30, -24, -14), 1.30: (27, -20, -6), 1.60: (24, -12, -1), 99: (24, -12, 0)}); k['pelvis'] = e({-9: (12, 0, 0), 0: (12, 0, 0), .46: (20, 0, 0), .74: (17, -4, -3), 1.0: (15, -8, -3), 1.40: (12, -6, 0), 99: (12, -4, 0)})
    hand = dict(L=e({-9: (.16, 1.04, -.36), 0: (.16, 1.04, -.36), .28: (.17, .92, -.40), .55: (.16, .76, -.44), .80: (.10, .62, -.42), 1.05: (.04, .50, -.36), 1.40: (.10, .50, -.40), 99: (.12, .52, -.40)}), R=e({-9: (-.21, 1.02, -.34), 0: (-.21, 1.02, -.34), .28: (-.24, .88, -.36), .55: (-.32, .66, -.24), .80: (-.42, .44, -.02), 1.05: (-.44, .28, .06), 1.24: (-.34, .40, -.14), 1.44: (-.20, .48, -.32), 99: (-.18, .48, -.34)}))
    k['hold'] = {s: [(0, laid(hand[s], e({0: (0, .35, -.94), .5: (0, 0, -1), 1.0: (0, -.75, -.66), 99: (0, -.45, -.89)}), (-x, -.35, .2), .5, True)), (LAID-.10, laid(hand[s], e({0: (0, .35, -.94), .5: (0, 0, -1), 1.0: (0, -.75, -.66), 99: (0, -.45, -.89)}), (-x, -.35, .2), .5))] for s, x in (('L', 1), ('R', -1))}
    k['look'] = e({-9: (0, 1.35, -6), 0: (0, 1.35, -6), .30: (-.4, .2, -1.4), .75: (-1.2, .1, -.1), 1.35: (-1.2, .1, .1), 99: (-1.1, .15, -.1)}); k['pull'] = [lambda t: 0., lambda t: 0.]; return k

# ---- round on his stomach
SWEEP, SWUNG, PUSH = 20.36, 8, 18   # degrees his trunk comes round over planted elbows (Posture.Sweep), the frames it takes him and the frames of a whole push
def lain(v):
    """The turns of a man on his front: how far he is tipped forward, which way he heads (to his left) and how far his left shoulder is up; degrees."""
    a = np.radians(v); return qmul(qmul(about(Y, -a[..., 1]), about(X, -a[..., 0])), about(Y, -a[..., 2]))
def boot(ahead, up): b = -unit(D(ahead, float)); u = unit(D(up, float)); u = unit(u-b*(u@b)); return m2q(np.stack([np.cross(u, b), u, b], -1))
def low(a, b, l1, l2, out, y):
    """The knee or elbow between a and b that lies on the ground at height y, on the side out points to."""
    d = b-a; r = np.linalg.norm(d, axis=-1, keepdims=True); n = d/r; r = np.minimum(r, l1+l2-2e-3); x = (l1*l1-l2*l2+r*r)/(2*r); h = np.sqrt(np.maximum(l1*l1-x*x, 1e-9)); c = a+n*x; o = unit(np.cross(n, Y)); o = o*np.sign(dot(o, out)); v = np.cross(n, o); v = v*np.sign(-v[:, 1:2]); s = np.clip((c[:, 1:2]-y)/np.maximum(-h*v[:, 1:2], 1e-6), -1, .98); return o*np.sqrt(1-s*s)+v*s
def rounding(name, r, legs, drags):
    """To his left on elbows and toes, push after push. Over planted elbows and boots his trunk swings round, chest off the ground; then his left elbow and right boot go on, then the other two. Every push begins and ends as he lies."""
    n = 3*PUSH+LEAD+TAIL; f = np.arange(n)-LEAD; push = np.clip(np.floor(f/PUSH), 0, 2).astype(int); u = np.clip(f/PUSH-push, 0, 1); live = ((f >= 0) & (f < 3*PUSH)).astype(float); j = lambda a: r.uniform(-a, a, 3)[push]; hump = lambda a, b: np.sin(np.pi*np.clip((u-a)/(b-a), 0, 1))**2*live; sm = lambda x: np.clip(x, 0, 1)**3*(10-15*np.clip(x, 0, 1)+6*np.clip(x, 0, 1)**2)
    swung = sm(u*PUSH/SWUNG)*live; came = SWEEP*(push+np.where(f >= 3*PUSH, 1, swung)); first, then = (.38+j(.015), .70+j(.015)), (.64+j(.015), .97+j(.01)); lag = lambda w: SWEEP*(swung-sm((u-w[0])/(w[1]-w[0])))*live; rise = lambda w: hump(*w); at = lambda p, lag: qrot(about(Y, np.radians(lag)), D(p, float))   # what stays where it is on the ground goes round to his right as he turns to his left
    A, B = rise(first), rise(then); big = 1+j(.18)
    boots = dict(L=(legs[0], then, B*(.35 if drags == 'L' else 1)), R=(legs[1], first, A*(.35 if drags == 'R' else 1))); elbows = dict(L=((.385, .045, -.745), first, A), R=((-.315, .045, -.725), then, B)); legsback = (lag(first)+lag(then))/2
    k = dict(hips=np.stack([.012*(A-B)*big, .092+.022*hump(.02, .55)*big+.006*(A+B), -.012*hump(.0, .5)], -1), pelvis=np.stack([91-3*hump(.02, .55), -.38*legsback, (5*B-5*A)*big], -1), trunk=np.stack([75-5*hump(.0, .5)*big, 5*hump(-.15, .35)-.12*legsback, (6*A-6*B)*big], -1), look=np.broadcast_to(D([0, .34, -6.]), (n, 3)))
    k['as'] = lain
    for s, side in (('L', 1), ('R', -1)):
        (ankle, F), when, up = boots[s]; l = lag(when); turn = about(Y, np.radians(l)); k['foot'+s] = (at(ankle, l)*(1-.05*up)[:, None]*[1, 0, 1]+np.stack([0*l, ankle[1]+.085*up*big, 0*l], -1), qmul(turn, np.broadcast_to(F, (n, 4)))); k['toe'+s] = k['foot'+s][1]; k['knee'+s] = np.broadcast_to(D([side, 0, .1]), (n, 3))
        k['elbow'+s] = np.broadcast_to(D([side, -.2, 0]), (n, 3)); k['hand'+s] = (np.zeros((n, 3)), np.broadcast_to(D([0, 0, 0, 1.]), (n, 4)))
    bow = np.zeros((n, 4)); held = lambda s: (((.60, .45, -.65), (.75, -.06, .66)) if s == 'R' else ((0, .49, -.87), (.99, -.09, -.06)))
    # hips first, then the chest over them; the elbows stand where they are planted and the hands hold the rifle between them
    for _ in range(3):
        P, Q, _o = bodies(k, bow); chest = Q[:, I['Chest']]; aim = about(Y, np.radians(-k['trunk'][:, 1]))
        for s, side in (('L', 1), ('R', -1)):
            hip = P[:, I['Leg'+s]]; k['knee'+s] = low(hip, k['foot'+s][0], rig.leg, rig.shin, D([side, 0, 0]), .050); place, when, up = elbows[s]; E = at(place, lag(when))+np.stack([0*up, .055*up*big, 0*up], -1); grip = qrot(aim, D([-.045, .105, -.80] if s == 'R' else [.075, .10, -.98])); y, x = (unit(qrot(aim, D(v, float))) for v in held(s)); H = m2q(np.stack([unit(x-y*dot(x, y)), y, np.cross(unit(x-y*dot(x, y)), y)], -1))
            wrist = E+unit(grip-E)*rig.forearm; k['hand'+s] = (wrist+qrot(H, D([0, PALM, 0])), H); k['elbow'+s] = E-(P[:, I['Arm'+s]]+wrist)/2
    P, Q, _o = bodies(k, bow); turn = about(Y, np.radians(-came)); yaw = np.radians(-came); P, Q = qrot(turn[:, None], P), qmul(np.broadcast_to(turn[:, None], Q.shape), Q); way = np.stack([0*yaw, 0*yaw, yaw], -1)
    t = f/FPS; return dict(name=name, span=3*PUSH/FPS, kit=None, hold=dict(L=[(0, SHUT)], R=[(0, SHUT)]), way=lambda x: float(np.interp(x, t, yaw)), made=(dict(t=t, tools={}, held=np.zeros((n, 4), bool)), P, Q), over=(LEAD, LEAD+SWUNG, LEAD+PUSH, LEAD+3*PUSH), ways=way)
TOES = dict(L=boot((.80, -.52, .20), (.30, .10, -.95)), R=boot((-.80, -.52, .20), (-.30, .10, -.95)))
SPREAD = (((.235, .112, .780), TOES['L']), ((-.245, .108, .775), TOES['R'])); DRAWN = (((.50, .100, .50), boot((.86, -.40, .10), (.25, .10, -.95))), ((-.17, .112, .815), TOES['R']))   # both legs out behind him; or his left knee drawn up beside him

# ---- once over on the ground
OVER = 1.9   # s: from his back on to his stomach, for a man who has just been patched up
ROLL = 1.2   # s: tucks in, over his back, on his stomach again
GIRTH = dict(Chest=(.24, .25, .26, .28, .30, .30, .33, .37, .40, .40, .40, .37, .33, .30, .30, .28, .26, .25), Hips=(.15, .16, .19, .22, .24, .26, .27, .27, .27, .27, .27, .27, .27, .26, .24, .22, .19, .16))   # how far his kit reaches from the middle of his chest, with the arms tucked in, and of his hips, which hang a little when he lies on his pack: every twenty degrees from the front round over his left side (measured on the finished soldiers)
SOLE = D([(s*.045, -ANKLE, z) for s in (-1, 1) for z in (.06, -.036, -.112, -.164)]+[(s*.045, .0, .055) for s in (-1, 1)])
def tumbling(name, r, late, heals=False):
    """Out of the way over his back, to his left, his rifle against his chest. He draws his arms in and his right leg starts him; hips, chest and head follow one after the other. The ground carries whatever of him is lowest, and he gets as far to the side as his girth is long. Late: his legs begin sooner and his shoulders follow later.
    Heals: only the second half of it, and slowly: he lies on his back, looks where he is going, brings his left knee over and comes round on to his stomach."""
    T = OVER+.2*late if heals else ROLL; n = int(round(T*FPS))+LEAD+TAIL; t = np.clip((np.arange(n)-LEAD)/FPS, 0, T); u = t/T; lag = .035 if late else .015
    def over(a, b, ramp=.36):   # sets off, runs even and comes to rest
        x = np.clip((u-a)/(b-a), 0, 1); f = np.linspace(0, 1, 801); v = np.minimum(1, np.minimum(f, 1-f)/ramp); v = v*v*(3-2*v); s = np.concatenate([[0], np.cumsum((v[1:]+v[:-1])/2)]); return 360*np.interp(x, f, s/s[-1])
    legs, hips, chest, head = (180+.5*over(a, b, .42) for a, b in ((.05, .72), (.12, .79), (.17+lag, .86), (.02, .78))) if heals else (over(.07-lag, .86), over(.09, .90), over(.11+lag, .93), over(.10+lag, .95, .30))
    tuck = (1 if heals else eased(u, 0, .20))*(1-eased(u, .80-.12*heals, 1)); close = (1 if heals else eased(u, .02, .22))*(1-eased(u, .76-.12*heals, .97)); spun = lambda a: about(Z, -np.radians(a))
    def girth(part, a): g = GIRTH[part]; return CubicSpline(np.arange(19)*20., list(g)+[g[0]], bc_type='periodic')(a % 360)
    hc, hh = girth('Chest', chest), girth('Hips', hips); gone = np.cumsum(np.concatenate([[0], np.diff(np.radians(chest))*(hc[1:]+hc[:-1])/2]))*.5+np.cumsum(np.concatenate([[0], np.diff(np.radians(hips))*(hh[1:]+hh[:-1])/2]))*.5
    spine = np.linalg.norm(rig.offset[I['Spine']])+np.linalg.norm(rig.offset[I['Chest']]); low_ = hh; tips = lambda up: np.degrees(np.arcsin(np.clip((hc+.2*up-low_)/spine, -.45, .45)))*tuck+(1-tuck)*15; tip = tips(0*u); seat = low_*tuck+(1-tuck)*.092   # his chest may lie higher than his hips
    def along(v):   # tipped up at the head end, then rolled about his length
        return qmul(about(X, np.radians(v[..., 0])), qmul(spun(v[..., 1]), np.broadcast_to(lain(D([90., 0, 0])), v.shape[:-1]+(4,))))
    k = {'as': along, 'hips': np.stack([gone+.012*0, seat, 0*u-.012*0], -1), 'pelvis': np.stack([tip*.35*tuck, hips, 0*u], -1), 'trunk': np.stack([tip, chest, 0*u], -1), 'look': np.stack([gone, 0*u+.3, 0*u-6], -1)}
    feet = {}
    for s, side in (('L', 1), ('R', -1)):
        first, F = SPREAD[0 if s == 'L' else 1]; swung = legs+((26 if s == 'L' else -6)*np.sin(np.pi*np.clip((u-.06)/.56, 0, 1))**2 if heals else 14*np.sin(np.pi*np.clip((u-.04)/.40, 0, 1))**2 if s == 'R' else -10*np.sin(np.pi*np.clip((u-.45)/.45, 0, 1))**2)
        tucked = qmul(spun(swung), np.broadcast_to(boot((side*.38, -.72, .58), (0, 0, -1)), (n, 4))); F = slerp(np.broadcast_to(F, (n, 4)), tucked, close); a = np.radians(swung); off = np.stack([side*.115*np.cos(a), -side*.115*np.sin(a), 0*a], -1); need = (-qrot(F[:, None], SOLE)[..., 1]).max(1)+.012; feet[s] = (off, need, F, first)
    rides = np.maximum(feet['L'][1]-feet['L'][0][:, 1], feet['R'][1]-feet['R'][0][:, 1]); rides = gaussian_filter1d(rides, 1.0, mode='nearest')
    for s, side in (('L', 1), ('R', -1)):
        off, need, F, first = feet[s]; flat_ = D(first)+np.stack([gone, 0*u, 0*u], -1); y = np.maximum(rides+off[:, 1], need); reach = .845; dy = y-(seat+side*0); z = np.sqrt(np.maximum(.845**2-(k["hips"][:, 1]-y)**2, .2))-(.26*np.sin(np.pi*np.clip((u-.03)/.70, 0, 1))**2 if heals and s == 'L' else 0); on = np.stack([gone+off[:, 0], y, z], -1); at = flat_*(1-close)[:, None]+on*close[:, None]; at[:, 1] = np.maximum(at[:, 1], (-qrot(F[:, None], SOLE)[..., 1]).max(1)+.008)
        k['foot'+s] = (at, F); k['toe'+s] = F; k['knee'+s] = qrot(spun(legs), D([side*.55, -.83, 0]))*close[:, None]+D([side, -.1, 0])*(1-close)[:, None]
    hands = lambda s: (((.60, .45, -.65), (.75, -.06, .66)) if s == 'R' else ((0, .49, -.87), (.99, -.09, -.06))); bow = np.zeros((n, 4)); elbows = dict(L=(.385, .045, -.745), R=(-.315, .045, -.725))
    for s in 'LR': k['hand'+s] = (np.zeros((n, 3)), np.broadcast_to(D([0, 0, 0, 1.]), (n, 4))); k['elbow'+s] = np.broadcast_to(D([1 if s == 'L' else -1, -.2, 0]), (n, 3))
    lift = 0*u; folds = {s: 0*u for s in 'LR'}; soft = lambda v, by: gaussian_filter1d(v, by, axis=0, mode='nearest')
    for turn in range(14):
        tip = tips(lift); k['trunk'] = np.stack([tip, chest, 0*u], -1); k['hips'][:, 1] = seat+.8*lift*tuck; k['pelvis'][:, 0] = tip*.35*tuck; P, Q, _o = bodies(k, bow); c, q = P[:, I['Chest']], Q[:, I['Chest']]; gun = unit(D([.16, .98, -.10]))
        for s, side in (('L', 1), ('R', -1)):
            E = D(elbows[s])+np.stack([gone, 0*u, 0*u], -1); grip = D([-.045, .105, -.80] if s == 'R' else [.075, .10, -.98])+np.stack([gone, 0*u, 0*u], -1); x, y = (unit(D(v, float)) for v in hands(s)[::-1]); y, x = x, y; y, x = (unit(D(v, float)) for v in hands(s)); H0 = m2q(np.stack([unit(x-y*dot(x, y)), y, np.cross(unit(x-y*dot(x, y)), y)], -1)); wrist = E+unit(grip-E)*rig.forearm
            p1, u1 = ([-.10, -.10, -.235], [.75, .1, -.65]) if s == 'R' else ([.02, .12, -.235], [-.75, .25, -.6]); H1 = fist(qrot(q, gun), qrot(q, unit(D(u1)))); p1 = c+qrot(q, D(p1)); p0 = wrist+qrot(np.broadcast_to(H0, (n, 4)), D([0, PALM, 0])); w = tuck[:, None]
            k['hand'+s] = (p0*(1-w)+p1*w, slerp(np.broadcast_to(H0, (n, 4)), H1, tuck)); k['elbow'+s] = unit(E-(P[:, I['Arm'+s]]+wrist)/2)*(1-w)+qrot(q, D([side*.55, -.80, .05]))*w
        # no elbow or hand goes into the ground: his arms fold over it, and once they are drawn in his chest rides on them
        for s in 'LR': k['elbow'+s] = soft(unit(unit(k['elbow'+s])+folds[s][:, None]*Y), 1.6)
        P, Q, _o = bodies(k, bow); under = 0*u
        for s in 'LR':
            top, elbow = P[:, I['Arm'+s]], P[:, I['Forearm'+s]]; folds[s] = np.clip(folds[s]+soft(6*np.maximum(.055-elbow[:, 1], 0)*(1-tuck), 1.0), 0, 1); under = np.maximum(under, .055-elbow[:, 1])
            palm = k['hand'+s][0]; under = np.maximum(under, np.maximum(.050-palm[:, 1], .060-top[:, 1]))
        lift = np.clip(lift+soft(.6*under*tuck, 1.2), 0, .09)
    P, Q, far = bodies(k, bow)
    # his head follows his chest, chin drawn in while he is on his back, and looks ahead again
    ahead = Q[:, I['Head']]; nods = 26*np.sin(np.radians(np.clip(chest, 0, 360)/2))**2; bent = qmul(along(np.stack([tip*.5, head, 0*u], -1)), about(X, -np.radians(nods))); q1 = slerp(ahead, bent, tuck); mid = slerp(Q[:, I['Chest']], q1, .5); Q[:, I['Neck']] = mid; Q[:, I['Head']] = q1; P[:, I['Head']] = P[:, I['Neck']]+qrot(mid, rig.offset[I['Head']])
    print(name, n, 'to the side %.2f m, legs %.3f' % (gone[-1], max(far['leg'+s].max() for s in 'LR')), 'hips %.2f to %.2f' % (P[:, 0, 1].min(), P[:, 0, 1].max()))
    f = lambda x: LEAD+int(round(x*n_)); n_ = T*FPS; ways = np.stack([gone, 0*u, 0*u], -1)
    return dict(name=name, span=T, kit=None, hold=dict(L=[(0, SHUT)], R=[(0, SHUT)]), ways=ways, over=(LEAD, LEAD+4, f(np.interp(270 if heals else 180, chest, u)), LEAD+int(round(n_))), made=(dict(t=(np.arange(n)-LEAD)/FPS, tools={}, held=np.zeros((n, 4), bool)), P, Q))

# ---- down a fast rope
ROPE, SLIDE, CLEAR = .25, 5.2, .5   # the rope hangs a quarter of a metre in front of him (Laws.RopeGrip); 18.3 m at 3.81 m/s with a g at either end (Laws.RopeTicks); what he does once he stands
def swell(r, t, step, size):
    """Slow uneven movement of about one swing in two steps, none at the ends."""
    k = np.arange(t[0]-2*step, t[-1]+3*step, step); return D([CubicSpline(k, r.normal(0, 1, len(k)))(t)*a for a in size]).T
def roping(name, r, way):
    """In the door with both fists on the rope he swings out round it until he faces the aircraft, takes it between his boots and slides: head beside the rope, knees apart, eyes on the ground and the man below. A second and a half above the ground he leans back and squeezes, lets go with his boots, lands on both of them one after the other, goes deep into his knees with his hips kept back from the rope, takes his hands off and only then bows forward. Everything is seen from the place the game gives his boots, which falls at g to begin with and stops at g."""
    T = SLIDE; n = int(round((T+CLEAR)*FPS))+LEAD+TAIL; t = np.clip((np.arange(n)-LEAD)/FPS, 0, T+CLEAR); at = lambda k, f=calm: f({(x if x >= 0 else T+x) if not isinstance(x, tuple) else T+x[0]: v for x, v in k.items()})(t); live = (eased(t, .7, 1.4)*(1-eased(t, T-1.3, T-.6)))[:, None]; j = lambda a: r.uniform(-a, a)
    wide = way == 'wide'; hi, lo = (1.655, 1.505) if not wide else (1.70, 1.475); up = 'R' if not wide else 'L'
    # hips, trunk and head
    hips = at({0: (0, .505, .14), .12: (0, .55, .115), .25: (0, .64, .075), .40: (0, .73, .04), .62: (0, .795, .02), .9: (0, .80, .02), T-1.8: (0, .80, .02), T-1.2: (0, .775, .045), T-.60: (0, .785, .035), T-.388: (0, .80, .0), T-.281: (0, .79, -.01), T-.174: (0, .7585, .01), T-.087: (0, .7126, .045), T: (0, .643, .085), T+.07: (0, .594, .115), T+.14: (0, .578, .125), T+.3: (0, .60, .07), T+.5: (0, .68, .01)}, line if False else calm)
    trunk = at({0: (27, 0, 0), .15: (24, 0, 0), .35: (10, 0, 0), .62: (-5, 0, 0), .9: (-7, 0, 0), T-1.8: (-7, 0, 0), T-1.2: (-14, 0, 0), T-.6: (-11, 0, 0), T-.3: (-1, 0, 0), T-.174: (1, 0, 0), T-.05: (3, 0, 0), T+.1: (8, 0, 0), T+.3: (25, 0, 0), T+.5: (20, 0, 0)}); pelvis = at({0: (12, 0, 0), .3: (5, 0, 0), .62: (-9, 0, 0), T-1.8: (-9, 0, 0), T-1.2: (-15, 0, 0), T-.6: (-10, 0, 0), T-.2: (0, 0, 0), T+.1: (5, 0, 0), T+.3: (13, 0, 0), T+.5: (9, 0, 0)})
    hips = hips+swell(r, t, .55, (.010, .008, .008))*live; trunk = trunk+swell(r, t, .60, (1.8, 2.6, 1.8))*live; pelvis = pelvis+swell(r, t, .60, (1.6, 2.4, 1.6))*live
    side = 1 if not wide else -1; eyes = at({0: (side*14, 52), .4: (side*20, 48), 1.2: (side*24, 42), 2.0: (side*21, 46), 2.9: (side*26, 38), T-1.7: (side*20, 50), T-.8: (side*14, 56), T-.3: (side*8, 50), T+.1: (side*4, 24), T+.5: (side*2, 6)}); a, e = np.radians(eyes).T; look = hips+D([0, .62, 0])+4*np.stack([np.sin(a)*np.cos(e), -np.sin(e), -np.cos(a)*np.cos(e)], -1)
    k = dict(hips=hips, trunk=trunk, pelvis=pelvis, look=look); drop = np.where(t > T-.3885, .5*9.81*np.clip(T-t, 0, None)**2, 0); falls = np.minimum(.5*9.81*t**2, 3.81*t)   # how high the game's place for his boots still is, and how far it has gone
    # boots: off the sill, round the rope, off it, one after the other on the ground
    for s, o in (('L', 1), ('R', -1)):
        first = (s == 'L') != wide; lands = T-.174+(0 if first else .045); aheadz = -.13 if first else .10; x = .067 if not wide else .062
        ankle = at({0: (.125, .095, .19), .10: (.125, .15, .185), .22: (.13, .20, .12), .38: (.135, .185, -.05), .52: (.10, .15, -.17), .64: (x, .12, -.20), T-1.8: (x, .12, -.20), T-1.1: (x, .10, -.215), T-.66: (x, .105, -.21), T-.45: (.13, .085, -.15), T-.30: (.165, .02, (aheadz-.10)/2), T-.174: (.175, -.05, aheadz), T+.6: (.175, .0, aheadz)}); ankle[:, 0] *= o
        grip_ = swell(r, t, .7, (.0, .012, .006))*live; ankle = ankle+grip_; stood = t >= lands-1e-6; free = np.maximum(ankle[:, 1], ANKLE-drop+.0); ankle[:, 1] = np.where(stood, ANKLE-drop, np.where(t > T-.45, free, ankle[:, 1])); ankle[stood, 2] = aheadz; ankle[stood, 0] = o*.175
        turn = at({0: (4, 6*0+4, 0), .22: (24, 8, 0), .64: (17, 9, 14), T-1.8: (17, 9, 14), T-1.2: (25, 10, 18), T-.62: (20, 9, 12), T-.40: (10, 10, 2), lands: (5, 13, 0), lands+.06: (0, 13, 0), T+.6: (0, 13, 0)}); F = euler(turn[:, 0], o*turn[:, 1], o*turn[:, 2]); k['foot'+s] = (ankle, F); k['toe'+s] = F
        k['knee'+s] = D([o, 0, 0])*at({0: .30, .6: .62, T-1.8: .62, T-1.2: .70, T-.3: .35, T+.1: .42, T+.5: .30})+D([0, .05, -1.])+swell(r, t, .8, (.10, 0, 0))*live
        # fists: on the rope until he stands, then in front of his chest, open
        upper = s == up; y0 = hi if upper else lo; h = at({0: 1.30 if upper else 1.145, .12: (1.345 if upper else 1.19), .25: 1.47 if upper else 1.32, .40: 1.60 if upper else 1.45, .62: y0, T-1.8: y0, T-1.2: y0-.055, T-.6: y0-.05, T-.388: y0-.03, T-.174: y0-.09, T-.087: y0-.14, T+.02: y0-.23, T+.6: y0-.25})[:, 0]+swell(r, t, .42, (.012,))[:, 0]*live[:, 0]
        rope = np.stack([0*h, h, 0*h-ROPE], -1); u = np.broadcast_to(D([-.5*o, .1 if upper else 0, -.86]), rope.shape); H = fist(np.broadcast_to(Y, rope.shape), u); off = at({0: 0, T+.03: 0, T+.16: .55, T+.34: 1, T+.6: 1})[:, 0]; away = np.stack([0*h+o*.17, hips[:, 1]+.42, hips[:, 2]-.33], -1); bow_ = np.sin(np.pi*off)[:, None]*D([o*.05, .02, .06]); ready = open_hand(s, np.broadcast_to(D([-.45*o, .35, -.85]), rope.shape), np.broadcast_to(D([-o*.8, -.55, .0]), rope.shape)); k['hand'+s] = (rope*(1-off[:, None])+away*off[:, None]+bow_, slerp(H, ready, off)); k['elbow'+s] = np.broadcast_to(D([o*.42, -.88, -.30]), rope.shape)
    q, (P, Q, far) = k, bodies(k, np.zeros((n, 4)))
    # all of it turns about the rope
    phi = np.radians(at({0: 180, .06: 177, .20: 150, .40: 88, .60: 36, .80: 8, .96: -4, 1.25: -1, T-1.0: 0, T: 0, T+.5: 0})[:, 0]+swell(r, t, 1.1, (6.5,))[:, 0]*live[:, 0]); turn = about(Y, phi); c = D([0, 0, -ROPE]); P = qrot(turn[:, None], P-c)+c; Q = qmul(np.broadcast_to(turn[:, None], Q.shape), Q)
    held = np.zeros((n, 4), bool); on = {s: t >= T-.174+(0 if (s == 'L') != wide else .045)-1e-6 for s in 'LR'}; held[:, 0] = held[:, 1] = on['L']; held[:, 2] = held[:, 3] = on['R']
    line_ = np.broadcast_to(c, (n, 3)); tools = dict(Rope=(line_, np.broadcast_to(Y, (n, 3)), np.broadcast_to(Z, (n, 3)))); f0 = lambda x: LEAD+int(round(x*FPS))
    return dict(name=name, span=T+CLEAR, kit=None, hold=dict(L=[(0, SHUT)], R=[(0, SHUT)]), shut=np.repeat(t[:, None] < T+.06, 2, 1), over=(LEAD, LEAD, f0(T), f0(T+.42)), made=(dict(t=(np.arange(n)-LEAD)/FPS, tools=tools, held=held), P, Q), told={a: (float(v.min()), float(v.max())) for a, v in far.items()})
# ---- up and down stairs
RUN, RISE, LIP, UPPER = 2.8/11, 2.79/11, .0245, 2.79   # every flight in the game is this one: eleven treads whose caps stand proud (Art/interior.py, StepRun)
CLIMBS, DESCENDS = .576, .70   # m/s along the ground of a man in a hurry on it (Laws.Stairs)
def board(d):
    """The floor so far from the edge of the lowest tread: the hall, eleven treads, the landing."""
    d = D(d, float); return np.where(d < 0, 0, np.where(d < 2.8, LIP+RISE*(1+np.floor(d/RUN)), UPPER))
def ride(d):
    """How high the game has a man there, in the middle of the flight (StepRun.Height)."""
    u = (d-RUN/2)/(2*RUN); i = np.floor(u); low = UPPER*np.clip((d+.145)/3.22, 0, 1); ramp = board(RUN*(2*i+.5))*(1-u+i)+board(RUN*(2*i+2.5))*(u-i); return low+(ramp-low)*eased(d, -.36, .04)*(1-eased(d, 2.82, 3.34))
def swing(a, va, b, vb, T, up):
    """The smoothest way for a boot from one tread to another, clear of every edge between them by three centimetres. a and b: how far ahead its ankle is, how high, and how far its toes point up (degrees); va and vb: how fast each of these goes."""
    n = max(9, int(round(T*60))+1); u = np.linspace(0, 1, n); h = T/(n-1); x0 = CubicSpline([0, T], D([a, b]), bc_type=((1, va), (1, vb)))(u*T); x0[:, 1] += .2*np.sin(np.pi*u)**2; room = .03*np.clip(np.minimum(u, 1-u)*7, 0, 1); edge = np.arange(-1, 11)*RUN-[9]+9*(np.arange(-1, 11) >= 0); top = np.minimum(board(edge+1e-6), UPPER)
    def path(z): x = x0.copy(); x[1:-1] += z.reshape(-1, 3)*[1, 1, 40]; return x
    def cost(z):
        x = path(z); p = np.radians(x[:, 2])[:, None]; v, w = D([-HEEL, FRONT, FRONT+.052]), D([-ANKLE, -ANKLE, .01-ANKLE]); far, high = x[:, :1]+v*np.cos(p)-w*np.sin(p), x[:, 1:2]+v*np.sin(p)+w*np.cos(p)   # heel, ball and toe
        into, above = (far if up else -far)[..., None]-edge, high[..., None]-top; clear = np.where((into > 0) & (above < 0), np.maximum(-into, above), np.hypot(np.minimum(into, 0), np.maximum(above, 0))).min(-1); smooth_ = np.diff(np.concatenate([[x[0]-D(va)*h], x, [x[-1]+D(vb)*h]]), 3, axis=0)*[100, 100, .3]
        return np.concatenate([smooth_.ravel(), pos(room[:, None]-clear).ravel()*300, pos(x[:, 1]-max(a[1], b[1]))*2.5, pos(-72-x[:, 2])*.2, pos(x[:, 2]-20)*.2])
    return CubicSpline(u*T, path(least_squares(cost, np.zeros((n-2)*3), max_nfev=60).x), bc_type=((1, va), (1, vb)))
def flight(name, r, up, bent):
    """Over a whole flight, a tread a step, from the hall to the landing or back. A tread is as deep as a boot is long. Going up he stands on it with all of his boot, leans into the climb, pulls himself over the upper leg and pushes off with the lower toes. Going down his toes are over the edge: he lets himself down on the upper leg and meets the next tread with the ball of his foot."""
    j = lambda a: r.uniform(-a, a); pace = CLIMBS if up else DESCENDS; floor = lambda w: board(w if up else -w); K = {}
    # where each boot stands along his way, when it comes down and when it leaves, all in metres of that way; 0 to 10 are the treads in the order he takes them
    if up: at = {-3: -.95, -2: -.46, -1: -.19, **{k: k*RUN+.070+j(.008) for k in range(11)}}; at.update({11: at[10]+.34, 12: at[10]+.81, 13: at[10]+1.36}); on, off = {k: x-.165+j(.006) for k, x in at.items()}, {k: x+.150 for k, x in at.items()}; off.update({-3: -.60, -2: on[0]-.194, -1: on[1]-.194, 10: at[10]+.165}); on.update({-1: -.385, 12: at[12]-.25, 13: at[13]-.27}); off.update({11: on[12]+.05, 12: on[13]+.05, 13: 9}); a, b = -.50, 3.24
    else: at = {k: (k-10)*RUN-.135+j(.008) for k in range(11)}; at.update({-1: at[0]-.42, -2: at[0]-.95, -3: at[0]-1.5, 11: at[10]+RUN+.01, 12: at[10]+.63, 13: at[10]+1.13}); on, off = {k: x-.110+j(.006) for k, x in at.items()}, {k: x+.158 for k, x in at.items()}; on[-1] = at[-1]-.16; off.update({-3: on[-1]-.22, -2: on[0]-.24, -1: on[1]-.235, 11: at[11]+.24}); on[12] = off[11]-.03; off[12] = on[12]+.3; on[13] = off[12]-.03; off[13] = 9; a, b = -3.42, .42
    n = int(round((b-a)/pace*FPS))//2*2; w = a+np.arange(n)/FPS*pace; leaves, meets = (-52, -7) if up else (-46, -25); held = np.zeros((n, 4), bool); d = w if up else -w
    for i, (s, side) in enumerate((('L', 1), ('R', -1))):
        mine = [k for k in sorted(at) if (k+i) % 2 == 0]; yaw = -side*((6 if up else 11)+j(2)); wide = {k: side*(.100 if up else .094)+j(.012) for k in mine}; foot = np.zeros((n, 3)); pitch = np.zeros(n)
        def stood(k, w):
            """Down on the ball of the foot, then flat, then the heel comes up."""
            p = calm({on[k]-1: meets, on[k]: meets, on[k]+(.05 if up else .085): 0, off[k]-(.115 if up else .125): 0, off[k]: leaves, off[k]+.02: leaves*1.18})(w)[..., 0]; return D([rolled(wide[k], -at[k], x, yaw)+[0, float(floor(at[k]+.09)), 0] for x in np.atleast_1d(p)]), np.atleast_1d(p)
        for k in mine: now = (w >= on[k]) & (w <= off[k]); held[now, 2*i+1] = True; foot[now], pitch[now] = stood(k, w[now]) if now.any() else (foot[now], pitch[now]); held[now, 2*i] = pitch[now] > -8
        for k, l in zip(mine, mine[1:]):
            now = (w > off[k]) & (w < on[l]); e = 1e-3
            if not now.any(): continue
            (p0, q0), (p1, q1), (p2, _) = stood(k, off[k]), stood(k, off[k]-e), stood(l, on[l]); (p0, p1, p2), q0, q1 = (x[0] for x in (p0, p1, p2)), q0[0], q1[0]; go = swing((-p0[2], p0[1], q0), ((p1[2]-p0[2])/e*pace, (p0[1]-p1[1])/e*pace, (q0-q1)/e*pace), (-p2[2], p2[1], meets), (.25, -.9 if up else -1.1, 0), (on[l]-off[k])/pace, up)((w[now]-off[k])/pace)
            foot[now] = np.stack([p0[0]+(p2[0]-p0[0])*eased(w[now], off[k], on[l]), go[:, 1], -go[:, 0]], -1); pitch[now] = go[:, 2]
        F = euler(-pitch, yaw+0*pitch, 0*pitch); K['foot'+s] = (foot, F); K['toe'+s] = np.where((pitch < -8)[:, None], euler(0*pitch, yaw+0*pitch, 0*pitch), F); K['knee'+s] = np.broadcast_to(D([side*(.16 if up else .24), .25, -1.]), (n, 3)); K['elbow'+s] = np.broadcast_to(D([side*.5, -.8, .2]), (n, 3))
    # his hips ride along with the game's point; they give as the new leg takes him, and over it he rises
    sway, dip, twist, list_, nod = ({} for _ in range(5))
    for k in sorted(at):
        s = 1 if k % 2 == 0 else -1; x = on[k]; sway[x+.13] = .030*s; dip[x+.07] = -.014; dip[x+.19] = .014; twist[x] = 6.*s; list_[x+.12] = 3.2*s; nod[x+.03] = 1.6; nod[x+.16] = -1.6
    sway, dip, twist, list_, nod = (line(v)(w)[:, 0] for v in (sway, dip, twist, list_, nod)); level = lambda flat_, steep: flat_+(steep-flat_)*eased(w, *((-.35, .15) if up else (-3.2, -2.75)))*(1-eased(w, *((2.75, 3.15) if up else (-.05, .30)))); aside = 0 if up or bent else -1
    high, back, lean, tuck = ((.845, .030, 27, 13) if bent else (.868, .022, 20, 9)) if up else ((.815, -.005, 15, 9) if bent else (.835, -.005, 8, 4)); hips = np.stack([sway, ride(d)+level(.80 if bent else .84, high)+dip, back-w], -1)
    K['pelvis'] = np.stack([level(10, tuck)+.5*nod, twist+10*aside, list_], -1); K['trunk'] = np.stack([level(22 if bent else 15, lean)+nod, -.55*twist+14*aside, -.3*list_], -1)
    eyes = calm({a-1: 1, **({a+.6: 1, a+1.: 0, a+1.7: 0, a+2.: 1, a+2.6: 1, a+2.9: 0} if bent else {}), b+1: 1 if up else .6})(w)[:, 0]; far, near = (np.stack([0*w, y, -w-ahead], -1) for y, ahead in ((hips[:, 1]+(1.55 if up else -.35), 3.), (floor(w+1.), 1.))); K['look'] = near+(far-near)*eyes[:, None]   # up the flight or down the hall, or on the next treads
    for _ in range(8):   # no lower than his legs ask
        K['hips'] = hips
        for s in 'LR': K['hand'+s] = K.get('hand'+s, (hips+[0, .4, -.4], np.broadcast_to(D([0, 0, 0, 1.]), (n, 4))))
        P, Q, reach = bodies(K, np.zeros((n, 4))); c, q = P[:, I['Chest']], Q[:, I['Chest']]; gun = qrot(q, unit(D([.42, .10, -.90])))
        K['handR'], K['handL'] = ((c+qrot(q, D(p)), fist(gun, qrot(q, unit(D(u))))) for p, u in (([-.10, -.06, -.27], [-.2, .5, -.8]), ([.06, -.02, -.55], [-.8, .5, .2]))); short = np.maximum(*(pos(reach['leg'+s]-.838) for s in 'LR'))
        if short.max() < .002: break
        hips = hips-np.stack([0*w, gaussian_filter1d(short, 2.2)*1.7, 0*w], -1)
    weight = bears(P, []); under = np.nanmin(np.stack([np.where(held[:, 2*i+1], np.linalg.norm(weight-K['foot'+s][0][:, [0, 2]]+[0, .06], axis=-1), np.nan) for i, s in enumerate('LR')]), 0); over = hips[:, 1]-ride(d); print(name, n, 'legs %.3f to %.3f, hips over the ramp %.3f to %.3f, his weight at most %.2f m from the middle of a boot, on average %.2f' % (min(reach['leg'+s].min() for s in 'LR'), max(reach['leg'+s].max() for s in 'LR'), over.min(), over.max(), np.nanmax(under), np.nanmean(under)), flush=True)
    f = lambda x: int(round((x-a)/pace*FPS)); return dict(name=name, span=n/FPS, kit=None, hold=dict(L=[(0, SHUT)], R=[(0, SHUT)]), ways=np.stack([0*w, -w, 0*w, ride(d)], -1), over=(1, f(on[0]), f(on[10]), n-3), made=(dict(t=np.arange(n)/FPS, tools={}, held=held), P, Q))
def SHUT(*_): raise NotImplementedError
SHUT.tool, SHUT.shut = None, True

def wiring(name, r, what):
    """More to do at the wire, with a strand of it between his fists: lifts it on to a hook, shakes the loops apart, picks one up on his right and lays it down further left, and on a knee presses the lowest one to the ground, draws the next one tight or passes it along."""
    v = WIRES[what]; T = v['T']; low = what in ('press', 'draw'); per = lambda d: line({**d, T: d[0]}, 'periodic'); k = dict(name=name, span=T, kit='Strand', elbowL=[.8, -.5, .3], elbowR=[-.8, -.5, .3]); k['L'], k['R'] = knelt() if low else FEET()
    if low: k.update(spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3))
    k['tools'] = dict(Strand=strand(per(v['way']))); k['hold'] = dict(L=[(0, grip('Strand', .23, False, 'z', True))], R=[(0, grip('Strand', -.23, True, 'z', True))])
    k['trunk'] = trunk = per(v['trunk']); k['pelvis'] = per(v['pelvis']) if 'pelvis' in v else lambda t: trunk(t)*[.42, .35, .2]-[0, 3, 0]; k['hips'] = per(v['hips']); k['look'] = calm({**v['look'], T: v['look'][0]}); return k

WIRES = dict(   # how long; the middle of the strand and how far it dips to his left; trunk, hips and eyes
    lay=dict(T=4.2, way={0: (-.06, .62, -.55, 0), .35: (-.11, .55, -.56, -3), .55: (-.11, .55, -.56, -3), 1.05: (-.10, .90, -.42, -9), 1.45: (.01, .98, -.42, 0), 1.90: (.15, .88, -.50, 8), 2.35: (.17, .56, -.58, 3), 2.60: (.17, .51, -.59, 0), 2.80: (.17, .55, -.585, 4), 3.02: (.17, .505, -.59, -3), 3.45: (.08, .66, -.52, 0)},
        trunk={0: (33, -6, -2), .35: (39, -11, -4), .55: (39, -11, -4), 1.05: (15, -13, -4), 1.45: (11, 0, 0), 1.90: (17, 12, 4), 2.35: (35, 13, 5), 2.60: (40, 12, 5), 2.80: (37, 12, 4), 3.02: (41, 12, 5), 3.45: (29, 5, 1)}, pelvis={0: (14, -6, 0), .45: (17, -8, -1), 1.05: (5, -8, 0), 1.45: (3, -3, 0), 1.90: (6, 3, 1), 2.60: (18, 4, 1), 3.02: (18, 4, 1), 3.45: (12, 0, 0)},
        hips={0: (-.02, .845, .02), .35: (-.035, .815, .01), .55: (-.035, .815, .01), 1.05: (-.03, .885, .07), 1.45: (0, .90, .06), 1.90: (.035, .885, .04), 2.35: (.04, .83, .01), 2.60: (.04, .81, .0), 2.80: (.04, .82, .005), 3.02: (.04, .808, .0), 3.45: (.02, .855, .03)}, look={0: (-.2, .4, -.8), .6: (-.2, .4, -.8), 1.4: (.3, .5, -1.0), 1.9: (.4, .3, -.9), 3.1: (.3, .3, -.8), 3.7: (-.1, .4, -.8)}),
    hook=dict(T=4.4, way={0: (0, .60, -.55, 0), .35: (0, .57, -.56, 0), .95: (.01, .98, -.42, -5), 1.30: (.01, 1.16, -.46, -3), 1.60: (.01, 1.14, -.57, 2), 1.85: (.01, 1.03, -.58, 6), 2.10: (.01, 1.05, -.54, 0), 2.32: (.01, 1.00, -.585, -5), 2.60: (.01, 1.05, -.50, 0), 2.80: (.01, 1.06, -.47, 0), 3.05: (.01, 1.03, -.52, 0), 3.8: (.0, .70, -.53, 0)},
        trunk={0: (35, 0, 0), .35: (38, 0, 0), .95: (17, -2, -2), 1.30: (9, 0, 0), 1.60: (14, 1, 1), 1.85: (20, 3, 3), 2.10: (17, 0, 0), 2.32: (21, -4, -3), 2.80: (9, -2, 0), 3.05: (13, 0, 0), 3.8: (30, 0, 0)}, pelvis={0: (15, -3, 0), .95: (6, -4, 0), 1.3: (2, -3, 0), 1.85: (6, -2, 1), 2.32: (7, -5, -1), 2.80: (0, -3, 0), 3.8: (12, -3, 0)},
        hips={0: (0, .84, .02), .35: (0, .82, .01), .95: (0, .885, .02), 1.30: (0, .905, .0), 1.60: (0, .90, -.03), 1.85: (.01, .885, -.03), 2.10: (0, .89, -.02), 2.32: (-.01, .885, -.03), 2.80: (0, .885, .06), 3.05: (0, .89, .03), 3.8: (0, .855, .02)}, look={0: (0, .5, -.7), .8: (0, 1.0, -.7), 2.9: (0, 1.05, -.7), 3.6: (0, .5, -.7)}),
    shake=dict(T=3.9, way={0: (0, .74, -.50, 0), .35: (0, .80, -.44, 8), .62: (0, .72, -.50, -12), .90: (0, .84, -.42, 12), 1.18: (0, .73, -.50, -12), 1.45: (0, .82, -.44, 9), 1.75: (0, .76, -.48, 0), 2.25: (.10, .90, -.36, 10), 2.70: (.15, .78, -.50, 6), 3.00: (.13, .62, -.58, 0), 3.35: (.05, .66, -.55, 0)},
        trunk={0: (24, -2, 0), .35: (18, 4, 3), .62: (24, -5, -4), .90: (15, 6, 4), 1.18: (23, -5, -4), 1.45: (17, 4, 3), 1.75: (20, 0, 0), 2.25: (10, 12, 4), 2.70: (21, 11, 5), 3.00: (33, 8, 3), 3.35: (31, 2, 0)}, pelvis={0: (9, -3, 0), .9: (4, 0, 1), 1.75: (7, -2, 0), 2.25: (1, 4, 1), 3.0: (14, 2, 0)},
        hips={0: (0, .87, .04), .35: (.01, .88, .06), .62: (-.01, .87, .04), .90: (.012, .885, .08), 1.18: (-.012, .87, .04), 1.45: (.01, .88, .06), 1.75: (0, .875, .05), 2.25: (.03, .885, .09), 2.70: (.04, .86, .02), 3.00: (.03, .83, .01), 3.35: (.01, .845, .02)}, look={0: (0, .6, -.9), 1.6: (0, .6, -.9), 2.1: (.7, .5, -1.1), 2.9: (.3, .4, -.8), 3.4: (0, .5, -.8)}),
    press=dict(T=4.0, way={0: (.02, .56, -.60, 0), .35: (.02, .60, -.59, 0), .75: (.02, .26, -.64, 0), 1.0: (.02, .175, -.65, 0), 1.30: (.02, .17, -.65, 4), 1.60: (.02, .17, -.65, -4), 1.90: (.02, .17, -.65, 0), 2.30: (.02, .48, -.62, 0), 2.70: (.02, .76, -.49, -4), 2.95: (.02, .79, -.44, -4), 3.35: (.02, .68, -.56, 0)},
        trunk={0: (29, 0, 0), .35: (25, 0, 0), .75: (46, 0, 0), 1.0: (54, 0, 0), 1.30: (55, 3, 2), 1.60: (55, -3, -2), 1.90: (54, 0, 0), 2.30: (38, 0, 0), 2.70: (15, -4, -1), 2.95: (12, -5, -1), 3.35: (24, -1, 0)}, hips={0: (0, .468, .01), .35: (0, .475, .02), 1.0: (0, .455, -.02), 1.9: (0, .455, -.02), 2.30: (0, .465, .0), 2.95: (0, .468, .04), 3.35: (0, .47, .02)}, look={0: (.02, .3, -.7), .9: (.02, .1, -.75), 2.2: (.02, .2, -.75), 2.8: (.02, .5, -1.0)}),
    **{'pass': dict(T=3.8, way={0: (-.06, .58, -.59, 0), .35: (-.09, .48, -.61, -3), .50: (-.09, .48, -.61, -3), .95: (-.08, .75, -.52, -7), 1.35: (.03, .80, -.46, 0), 1.75: (.12, .74, -.54, 7), 2.15: (.14, .45, -.61, 2), 2.35: (.14, .40, -.615, 0), 2.60: (.14, .44, -.61, 4), 2.80: (.14, .40, -.615, -3), 3.25: (.05, .58, -.59, 0)},
        trunk={0: (28, -6, -1), .35: (34, -12, -3), .50: (34, -12, -3), .95: (13, -13, -3), 1.35: (10, 1, 0), 1.75: (18, 13, 3), 2.15: (34, 14, 4), 2.35: (38, 13, 4), 2.60: (35, 13, 4), 2.80: (38, 13, 4), 3.25: (25, 4, 1)}, hips={0: (-.01, .47, .01), .45: (-.015, .462, .0), 1.15: (0, .475, .04), 1.75: (.015, .472, .02), 2.35: (.02, .458, -.01), 2.80: (.02, .458, -.01), 3.25: (.005, .47, .015)}, look={0: (-.2, .3, -.7), .6: (-.2, .3, -.7), 1.3: (.3, .4, -.9), 2.8: (.3, .2, -.7), 3.4: (-.1, .3, -.7)})},
    draw=dict(T=3.6, way={0: (0, .58, -.59, 0), .30: (0, .62, -.60, 0), .70: (0, .76, -.56, 3), 1.00: (0, .82, -.54, 0), 1.35: (.02, .77, -.42, 5), 1.55: (.02, .77, -.39, 5), 1.85: (.01, .79, -.49, 2), 2.20: (.0, .77, -.38, -6), 2.40: (.0, .77, -.38, -6), 2.80: (0, .75, -.54, 0), 3.20: (0, .63, -.59, 0)},
        trunk={0: (28, 0, 0), .30: (30, 0, 0), 1.00: (24, 0, 0), 1.35: (10, 9, 2), 1.55: (8, 10, 2), 1.85: (18, 1, 0), 2.20: (7, -11, -3), 2.40: (7, -11, -3), 2.80: (21, 0, 0), 3.20: (27, 0, 0)}, hips={0: (0, .468, .01), 1.00: (0, .472, -.005), 1.55: (0, .468, .045), 1.85: (0, .47, .02), 2.30: (0, .466, .05), 2.80: (0, .47, .01)}, look={0: (0, .5, -.8), .7: (0, .8, -.8), 2.5: (0, .7, -.9), 3.0: (0, .5, -.8)}))

def easing(name, r, b):
    """Between two spells of hammering his left hand stays on the iron. He lets the mallet hang, straightens his back, wipes his face on his sleeve and looks along the work."""
    X, H, Z = b['at']; az = b['az']; a = D([np.sin(np.radians(az)), 0, -np.cos(np.radians(az))]); low = b is DOWN; T = 5.0; on = [*(D([X, H+FACE, Z])-a*HEAD), 3, az]; hang = (-.40, .50 if low else .80, -.06 if low else .0, -58, -14); face = b['hips'][1][1]+.60
    legs = [({0: on, .30: D(on)+[-.06, .03, .05, 6, -4], .95: hang}, 0, 0), ({.95: hang, 1.25: D(hang)+[-.005, -.01, .01, -3, 0], 1.55: hang}, 0, 0), ({1.55: hang, 2.05: (-.24, face-.10, -.30, 40, -8), 2.35: (-.10, face, -.33, 62, 10)}, 0, 0), ({2.35: (-.10, face, -.33, 62, 10), 2.75: (-.20, face-.01, -.30, 56, -6)}, 0, 0), ({2.75: (-.20, face-.01, -.30, 56, -6), 3.35: hang, 3.9: hang}, 0, 0), ({3.9: hang, 4.5: D(on)+[-.05, .06, .05, 10, -3], T: on}, 0, 0)]
    iron = {0: (X, H, Z, 0, 0), .5: (X, H, Z, 0, 0), .9: (X+.012, H, Z, 2, 0), 1.3: (X-.008, H, Z, -1.5, 0), 1.7: (X, H, Z, 0, 0), T: (X, H, Z, 0, 0)}; mix = lambda n, u, *j: tuple(D(b[n][0])*(1-u)+D(b[n][1])*u+D(j)); side = r.choice([-1, 1]); L, R = b['boots'](); tall = 0 if low else .012; back = (8, 0, 1) if low else (5, -4, 1)
    k = dict(name=name, span=T, kit='Mallet', tools={'Mallet': mallet(pieces(*legs)), b['iron']: stake(calm(iron))}, hold=dict(R=[(0, grip('Mallet', 0, True, 'z'))], L=[(0, grip(b['iron'], 0, True, 'z', True))]), elbowL=[.7, -.7, .1], elbowR=[-.8, -.5, .1], L=L, R=R, **b['also'])
    h = lambda u, *j: mix('hips', u, *j); k['hips'] = line({0: h(.2, 0, 0, 0), 1.1: h(.9, .01, tall*.6, 0), 2.4: h(.9, .015, tall, 0), 3.7: h(.9, .01, tall*.6, 0), T: h(.2, 0, 0, 0)}, 'periodic'); k['trunk'] = line({0: mix('trunk', .2, 0, 0, 0), 1.1: D(back)+[3, 0, 0], 1.9: back, 2.45: D(back)+[4, 4, 0], 3.2: back, 3.9: D(back)+[4, 0, 0], T: mix('trunk', .2, 0, 0, 0)}, 'periodic'); k['pelvis'] = line({0: mix('pelvis', .2, 0, 0, 0), 1.2: (3, -6, 1), 3.6: (3, -6, 1), T: mix('pelvis', .2, 0, 0, 0)}, 'periodic')
    k['look'] = calm({0: b['look'], .9: (side*1.6, .7, -2.4), 1.7: (side*1.4, .9, -2.4), 2.1: (0, face+.1, -1.8), 2.8: (0, face, -1.8), 3.3: (-side*2.2, 1.0, -2.4), 3.9: (-side*1.6, .9, -2.0), 4.5: b['look'], T: b['look']}); return k

# ---- a steel bar, 1.35 m: whoever builds on his feet rams earth firm with it and moves heavy pieces with his weight on its end
FOOTED, HIGHER, NEARER = 1.18, -.02, -.38   # from the bar's origin to its lower end, and where his two fists sit
def bar(way):
    """Its lower end, how steep it is and how far its upper end lies over to his right (0 towards him)."""
    def f(t): x, y, z, el, az = way(t); e, a = np.radians(el), np.radians(az); up = D([-np.sin(a)*np.cos(e), np.sin(e), np.cos(a)*np.cos(e)]); return D([x, y, z])+up*FOOTED, up, unit(D([0, 0, 1.])-up*up[2])
    return f
def barred(name, r, what):
    """Rams the earth firm round something, blow beside blow; gets the end of the bar under it and heaves twice; or rights the bar, treads the earth down beside it and rams once more. In between the bar stands before him."""
    X, Z = -.07, -.52; way = {0: (X, 0, Z, 88, 60)}; H, K, V = (0, .912, .02), (14, -3, 0), (3, -6, 0); body = dict(hips={0: H}, trunk={0: K}, pelvis={0: V}); legs = []; at = 0.; now = D(way[0], float); j = lambda a: r.uniform(-a, a); L, R = FEET(); look = {0: (X, .1, Z-.05)}; hold = dict(L=[(0, grip('Picket', NEARER, True, 'z', True))], R=[(0, grip('Picket', HIGHER, True, 'z', True))])
    def pose(t, h, k, v): body['hips'][t], body['trunk'][t], body['pelvis'][t] = h, k, v
    def go(t, *v): nonlocal at, now; v = D(v, float); legs.append(({at: now, t: v}, 0, 0)); at, now = t, v
    def ram(x, z, high):   # up with arms and back, down with weight as well, faster than it would fall; it stops dead and gives a little
        nonlocal at, now; a = at; up, dn = .42+.25*(high-.25), .19; T1, T2 = a+up, a+up+dn; to = D([x, -.012, z, 88+j(1.5), 60]); top = D([(now[0]+2*x)/3, high, (now[2]+2*z)/3, 86, 60]); u = (x-X)*60
        legs.append(({a: now, a+.4*up: now+(top-now)*[.3, .38, .3, .4, .4], T1: top}, 0, 0)); legs.append(({T1: top, T1+.5*dn: top+(to-top)*[.7, .36, .7, .5, .5], T2: to}, 0, (0, -2.1*high/dn, 0, 0, 0))); legs.append(({T2: to, T2+.05: to+[0, .012, 0, 0, 0], T2+.14: to+[0, .012, 0, 0, 0]}, 0, 0)); at, now = T2+.14, to+[0, .012, 0, 0, 0]
        pose(T1, (.3*(x-X), .935, .045), (2, u*.4, 0), (-1, -4, 0)); pose(T2+.03, (.3*(x-X), .868, -.01), (28, u, 0), (10, -6, 0)); look[T2] = (x, 0, z)
    if what in ('ram', 'round'):
        spots = [(.03, -.57, .24), (-.14, -.60, .30), (-.05, -.53, .27)] if what == 'ram' else [(-.17, -.53, .22), (-.10, -.62, .30), (.02, -.61, .28), (.04, -.52, .25), (X, Z, .20)]
        for x, z, h in spots: ram(x+j(.015), z+j(.015), h)
        if what == 'ram':   # stands it down, sees whether that will do
            go(at+.45, X, 0, Z, 88, 60); pose(at, (0, .905, .04), (9, -3, 0), (2, -6, 0)); look[at] = (.25, .1, -.8); go(at+.6, X, 0, Z, 87, 60); look[at-.1] = (-.2, .1, -.8); T = at+.25
        else: T = at+.30
    elif what in ('heave', 'prise'):
        x, z = .44, -.80; n = 2 if what == 'heave' else 3; low = 30 if what == 'heave' else 37; go(.34, .22, .15, -.66, 70, 56); go(.62, x-.03, .09, z+.10, 53, 58); go(.80, x, .03, z, 50, 58); pose(.40, (-.03, .90, .05), (12, -10, 0), (4, -10, 0)); pose(.80, (-.05, .875, .02), (22, -14, 2), (9, -12, 1)); look[.7] = (x, .05, z)
        for i in range(n):   # his weight comes on to it slowly, the piece gives, he holds it and lets it down
            a = at; press = low+j(2)+(4 if i == 0 else 0); up, stay = (.62, .34) if what == 'heave' else (.34, .10); go(a+.10, x, .03, z, 49, 58); go(a+up, x, .055, z-.01, press, 60); go(a+up+stay, x, .055, z-.01, press-1.5, 60); f = (50-press)/20
            pose(a+.12, (-.05, .885, .01), (24, -15, 2), (9, -12, 1)); pose(a+up+.03, (-.06, .895-.115*f, -.02), (25+15*f, -20, 5), (11+8*f, -14, 2)); pose(a+up+stay, (-.06, .89-.115*f, -.02), (26+15*f, -20, 5), (12+8*f, -14, 2)); a = at
            if i+1 < n: go(a+.34, x-.03, .06, z+.05, 48, 58); go(a+.52, x+.01, .03, z-.01, 50, 58); pose(a+.36, (-.04, .88, .04), (20, -13, 1), (7, -11, 0)); pose(a+.52, (-.05, .875, .01), (24, -15, 2), (9, -12, 1))
        a = at; go(a+.36, x-.05, .10, z+.10, 56, 58); go(a+.70, .20, .14, -.64, 74, 58); go(a+1.02, X, 0, Z, 88, 60); pose(a+.40, (-.04, .885, .05), (16, -12, 1), (6, -11, 0)); pose(a+1.0, (0, .885, .02), (15, -5, 0), (5, -7, 0)); T = at+.22; look[a+.7] = (.1, .1, -.7); up = hold['R'][0][1]; free = lambda f, m: laid((-.36, 1.02, -.34), f, m, .5); hold['R'] = [(0, up), (.22, free((-.2, .3, -1), (.8, -.5, 0))), (.48, grip('Picket', HIGHER, False, 'z', True)), (a+.36, free((-.2, .3, -1), (.8, -.5, 0))), (a+.62, up)]
    else:   # 'firm': pulls it upright, treads twice beside its foot, one more blow
        for t, el, az in ((.45, 80, 10), (.62, 80, 10), (1.0, 86, 175), (1.18, 86, 175), (1.45, 88, 60)): go(t, X, 0, Z, el, az)
        pose(.5, (0, .885, .075), (7, -3, 0), (1, -6, 0)); pose(1.08, (0, .895, .0), (17, -3, 0), (6, -6, 0)); go(3.0, X, 0, Z, 88, 60); on = lambda y, x=-.02, z=-.40: (x, .095+y, z)
        R = Boot((-9, 1.42, -.17, .16, -20), (2.98, 99, -.17, .16, -20), air={1.70: (-.17, .30, -.16), 1.92: on(.17), 2.06: on(-.008), 2.16: on(-.008), 2.34: on(.17, .0, -.43), 2.48: on(-.010, .02, -.45), 2.60: on(-.010, .02, -.45), 2.80: (-.17, .22, -.10)}, pitch={-9: 0, 1.36: 0, 1.50: -16, 1.75: 0, 2.7: 0, 2.98: 6, 3.05: 0, 99: 0})
        pose(1.52, (.06, .905, .0), (13, -4, 2), (4, -6, 1)); pose(1.92, (.125, .905, -.05), (13, 2, 4), (5, 0, 2)); pose(2.08, (.11, .885, -.09), (18, 3, 3), (6, 2, 2)); pose(2.33, (.125, .905, -.06), (13, 2, 4), (5, 0, 2)); pose(2.50, (.11, .882, -.09), (19, 3, 3), (6, 2, 2)); pose(2.95, (.05, .90, .0), (13, -3, 1), (4, -5, 0)); look[1.2] = (0, .7, -.7); look[2.0] = (-.1, 0, -.5); look[2.9] = (X, 0, Z); go(3.1, X, 0, Z, 88, 60); ram(X, Z, .22); T = at+.35
    T = round(T*FPS)/FPS; legs.append(({at: now, T: D(way[0], float)}, 0, 0)); pose(T, H, K, V); look[T] = look[0]; f = pieces(*legs); k = dict(name=name, span=T, kit='Picket', tools=dict(Picket=bar(lambda t: f(min(max(t, 0), T-1e-9)))), hold=hold, elbowL=[.7, -.6, .3], elbowR=[-.8, -.3, .35], L=L, R=R, look=calm(look), clear=[('Picket', -1.15, .16, e, d) for e, d in ((('LegL', 'ShinL'), .10), (('LegR', 'ShinR'), .10), (('Hips', 'Chest'), .17), (('Neck', 'Head'), .16))])
    k.update({n: line(v, 'periodic') for n, v in body.items()}); return k

# ---- the round for a launcher
LAP, PACKED, GIVEN = (.11, .66, -.40, 14, 0, 0), (.70, .86, -.44, 0, 0, -86), (.52, .90, -.16, 84, 0, 0)   # where the round lies on his thigh, where the gunner has it on his pack, and where that man's left hand waits for it, with the loader beside him left shoulder to left shoulder (Person.LoaderPlace)
def serving(name, r, what):
    """On a knee beside the gunner and the other way round: takes a round off that man's pack on to his own thigh; twists the caps off its ends; looks where the gunner is; hands it over and claps him on the shoulder. The round lies along the long side of `sack`."""
    j = lambda a: r.uniform(-a, a); k = dict(name=name, kit='Bag', elbowL=[.8, -.5, .3], elbowR=[-.8, -.5, .3], spot=dict(R=(-.14, .03)), kneeR=(-.12, -1, -.3)); k['L'], k['R'] = knelt()
    body = {0: (15, 9, 0)}; hips = {0: (-.005, .47, .03)}; look = {0: (.1, .6, -.42)}; way = {0: LAP, 9: LAP}; end = lambda s, x=.23, z=.0: under('Bag', x*s, -.066, z, (-.25*s, 0, -1), (-.1*s, 1, .1)); L, R = [(0, end(1))], [(0, end(-1))]
    free = lambda s, *at: laid(at, (.05*s, -.45, -.9), (-.35*s, -.9, .1), .5)
    if what == 'take':
        T = 3.6; way = {0: PACKED, .92: PACKED, 1.30: (.67, 1.10, -.42, 0, 0, -84), 1.62: (.56, 1.12, -.44, 8, 2, -62), 2.05: (.26, .92, -.46, 16, 4, -18), 2.55: (.12, .68, -.41, 14, 0, 0), 2.7: LAP, T: LAP}
        body = {0: (14, 16, 0), .45: (24, 44, 4), .9: (27, 50, 5), 1.3: (15, 46, 0), 1.62: (10, 40, -2), 2.05: (9, 24, -2), 2.55: (17, 9, 0), T: (15, 9, 0)}; hips = {0: (-.005, .47, .03), .8: (.05, .475, .01), 1.4: (.03, .49, .02), 2.1: (.0, .485, .04), T: (-.005, .47, .03)}
        look = {0: (.7, .8, -.45), 1.5: (.65, 1.0, -.44), 2.3: (.15, .7, -.42), T: (.1, .6, -.42)}; L = [(0, free(1, .30, .72, -.46)), (.50, end(1))]; R = [(0, free(-1, -.02, .74, -.50)), (.62, end(-1))]; k['seen'] = dict(Bag=(.80, 99)); k['load'] = [(calm({0: 0, .95: 0, 1.1: 12, T: 12}), 'Bag', 0)]
    elif what in ('caps', 'far'):
        s = -1 if what == 'caps' else 1; T = 4.0; q = -s; X = .47
        o = euler(0, LAP[3], 0); at = lambda x, y, z: D(LAP[:3])+qrot(o, D([x*s, y, z]))
        P = {0: at(X+.02, .10, .06), .45: at(X, .075, .02), .75: at(X, .045, -.055), .95: at(X+.02, .11, .02), 1.15: at(X, .075, .02), 1.45: at(X, .045, -.055), 1.62: at(X+.03, .03, -.02), 1.85: at(X+.17, .05, .02), 2.25: (s*(.58+.05*(s > 0)), .30, -.26), 2.5: (s*(.60+.05*(s > 0)), .20, -.24), 2.8: at(X+.10, .16, .06), T: at(X+.02, .10, .06)}
        hand = laid(calm(P), calm({0: (-.3*s, -.35, -.9), .75: (-.2*s, -.85, -.45), 1.15: (-.3*s, -.35, -.9), 1.45: (-.2*s, -.85, -.45), 1.85: (.1*s, -.7, -.7), 2.4: (.2*s, -.9, -.4), 3.0: (-.3*s, -.35, -.9), T: (-.3*s, -.35, -.9)}), calm({0: (-.5*s, -.8, .1), 2.0: (-.7*s, -.6, .1), 2.4: (-.3*s, -.9, .2), 3.0: (-.5*s, -.8, .1), T: (-.5*s, -.8, .1)}), .6)
        mine = [(0, end(s)), (.22, hand), (3.25, end(s))]; L, R = (L, mine) if s < 0 else (mine, R)
        body = {0: (15, 9, 0), .5: (19, 9-13*q, 0), 1.6: (20, 9-13*q, 0), 2.3: (23, 9-24*q, -3*q), 3.0: (17, 9-6*q, 0), T: (15, 9, 0)}; hips.update({2.3: (-.005-.02*q, .468, .025), T: hips[0]}); look = {0: (.1, .6, -.42), .4: tuple(at(X, 0, 0)), 1.6: tuple(at(X, 0, 0)), 2.2: (s*.6, .2, -.25), 2.9: (.1, .6, -.42), T: (.1, .6, -.42)}
    elif what == 'look':
        T = 3.4; look = {0: (.1, .6, -.42), .45: (.85, 1.0, -.1), 1.2: (.85, 1.0, -.1), 1.7: (-1.6, 1.0, -3), 2.5: (-.6, 1.0, -3), 3.0: (.1, .6, -.42), T: (.1, .6, -.42)}; body = {0: (15, 9, 0), .6: (12, 20, 0), 1.2: (12, 20, 0), 1.8: (11, 0, 0), 2.5: (11, 3, 0), T: (15, 9, 0)}
        way = {0: LAP, .9: LAP, 1.15: (LAP[0]+.015, LAP[1]+.045, LAP[2]+.01, 12, -3, 2), 1.4: LAP, T: LAP}
    else:
        T = 3.4; way = {0: LAP, .35: (.16, .78, -.40, 30, 0, 2), .72: (.40, .92, -.24, 74, 0, 0), .95: GIVEN, 1.55: GIVEN, T: GIVEN}; body = {0: (15, 9, 0), .4: (12, 26, 0), .95: (17, 60, 2), 1.6: (17, 60, 2), 2.0: (16, 62, 3), 2.35: (16, 60, 3), 2.9: (13, 24, 0), T: (13, 14, 0)}
        hips = {0: (-.005, .47, .03), .95: (.045, .48, .02), 2.3: (.045, .48, .02), T: (-.005, .47, .03)}; look = {0: (.1, .6, -.42), .3: (.5, .9, -.2), 1.4: (.6, .95, -.1), 1.9: (.85, 1.05, -.1), 2.4: (.85, 1.05, -.1), 2.9: (-.4, 1.0, -3), T: (-.4, 1.0, -3)}
        pat = laid(calm({0: (.5, 1.08, -.02), 1.95: (.55, 1.08, .0), 2.12: (.63, .985, -.05), 2.24: (.57, 1.06, .0), 2.40: (.63, .985, -.05), 2.6: (.52, 1.04, -.02), T: (.4, .9, -.1)}), (.9, .05, -.4), (.1, -1, 0), .5)
        L = [(0, end(1)), (1.62, pat), (2.75, free(1, .24, .62, -.42))]; R = [(0, end(-1)), (1.42, free(-1, -.10, .66, -.40))]; k['seen'] = dict(Bag=(-9, 1.62)); k['load'] = [(calm({0: 12, 1.0: 12, 1.4: 0, T: 0}), 'Bag', 0)]
    hips.setdefault(T, hips[0]); k.setdefault('load', [(lambda t: 6., 'Bag', 0)]); k['span'] = T; k.update(dict(once=True) if what in ('take', 'give') else {}); around = 'periodic' if what in ('caps', 'far', 'look') else 'not-a-knot'; tr = calm(body) if around != 'periodic' else line(body, around); k['trunk'] = tr; k['pelvis'] = lambda t: tr(t)*[.45, .5, .3]-[0, 2, 0]; k['hips'] = calm(hips); k['look'] = calm(look); k['tools'] = dict(Bag=sack(calm(way))); k['hold'] = dict(L=L, R=R); k['until'] = T-.3; return k

BEFORE, ALOFT, PASSED = (.02, .068, -1.03, 8, 0, 0), (.70, .40, -.80, 80, 0, 0), (.49, .27, -.55, 82, 0, 0)   # the same for two men who lie: on the ground before him, on the gunner's pack, at his left hand
def serving_low(name, r, what):
    """The same, lying beside the gunner head to head: his right elbow carries him, his left arm brings the round over; he twists the caps off on the ground."""
    T = dict(take=3.4, caps=3.8, far=3.8, look=3.4, give=3.2)[what]; n = int(round(T*FPS))+LEAD+TAIL; t = (np.arange(n)-LEAD)/FPS; once = what in ('take', 'give'); u = t if once else t % T; rnd = r.uniform(-1, 1, 3); on = lambda f: D([np.atleast_1d(f(x)) for x in u], float)
    lies = {0: (75, 3, 5)}; pel = {0: (90, 0, 1)}; look = {0: (.1, .05, -1.1)}; way = {0: BEFORE, 9: BEFORE}; top = lambda x: under('Bag', x, .070, .02, (0, -.25, -1), (0, -1, -.15)); L, R = [(0, top(.10))], [(0, top(-.17))]
    flat = lambda *at: laid(at, (.25, -.12, -1), (0, -1, 0), .5); ground = lambda *at: laid(at, (.35, -.1, -1), (0, -1, 0), .5)
    if what == 'take':
        way = {0: ALOFT, .80: ALOFT, 1.10: (.66, .47, -.80, 78, 0, 0), 1.55: (.52, .34, -.90, 60, 0, 4), 2.05: (.22, .13, -1.01, 26, 0, 3), 2.35: BEFORE, 9: BEFORE}; lies = {0: (75, 4, 6), .6: (69, 14, 20), 1.1: (66, 15, 23), 1.6: (69, 11, 18), 2.3: (75, 3, 6), T: (75, 3, 5)}; pel = {0: (90, 0, 1), .8: (89, 2, 7), 1.6: (89, 1, 5), 2.4: (90, 0, 1), T: (90, 0, 1)}
        look = {0: (.6, .4, -.8), 1.2: (.6, .4, -.8), 1.9: (.2, .1, -1.0), 2.6: (.1, .05, -1.1), T: (.1, .05, -1.1)}; L = [(0, flat(.22, .03, -.92)), (.50, top(.0)), (2.75, top(.10))]; R = [(0, ground(-.10, .03, -1.0)), (2.40, top(-.17))]
    elif what in ('caps', 'far'):
        s = -1 if what == 'caps' else 1; X = .50; o = euler(0, BEFORE[3], 0); at = lambda x, y, z: D(BEFORE[:3])+qrot(o, D([x*s, y, z])); near = s < 0; X = .42 if near else .50   # his planted elbow lets the right hand no further out: the round slides towards it
        if near: way = {0: BEFORE, .35: (.12, .068, -1.05, 10, 0, 0), 2.9: (.12, .068, -1.05, 10, 0, 0), 3.3: BEFORE, T: BEFORE, 9: BEFORE}; at = lambda x, y, z: D([.12, .068, -1.05])+qrot(o, D([x*s, y, z]))
        P = {0: at(X-.1, .09, .03), .42: at(X, .080, .02), .70: at(X, .050, -.05), .90: at(X, .10, .01), 1.10: at(X, .080, .02), 1.38: at(X, .050, -.05), 1.6: at(X+.01, .06, .03), 1.85: at(X+.10, .06, .07), 2.15: at(X+.10, .02, .16), 2.45: at(X+.02, .12, .10), T: at(X-.1, .09, .03)}
        hand = laid(line(P, 'periodic'), calm({0: (-.1*s, -.3, -.95), .7: (-.1*s, -.5, -.8), 1.1: (-.1*s, -.3, -.95), 1.38: (-.1*s, -.5, -.8), 1.8: (.2*s, -.35, -.9), T: (-.1*s, -.3, -.95)}), (-.15*s, -1, -.05), .6); mine = [(0, top(s*(.17 if near else .10))), (.20, hand), (2.95, top(s*(.17 if near else .10)))]; L, R = (L, mine) if near else (mine, R)
        lies = {0: (75, 3, 5), .5: (73, -3 if near else 9, 3 if near else 12), 1.6: (73, -3 if near else 9, 3 if near else 12), 2.2: (73, -3 if near else 10, 3 if near else 13), T: (75, 3, 5)}; pel = {0: (90, 0, 1), .6: (90, 0, 1 if near else 4), 2.2: (90, 0, 1 if near else 4), T: (90, 0, 1)}; look = {0: (.1, .05, -1.1), .4: tuple(at(X, 0, 0)), 1.7: tuple(at(X, 0, 0)), 2.15: tuple(at(X+.1, -.05, .1)), 2.8: (.1, .05, -1.1), T: (.1, .05, -1.1)}
    elif what == 'look': lies = {0: (75, 3, 5), .6: (70, 9, 6), 1.3: (70, 9, 6), 1.9: (69, -3, 4), 2.7: (70, -2, 4), T: (75, 3, 5)}; look = {0: (.1, .05, -1.1), .5: (.9, .35, -.8), 1.2: (.9, .35, -.8), 1.8: (-1.6, .9, -4), 2.5: (-.4, .9, -4), 3.0: (.1, .05, -1.1), T: (.1, .05, -1.1)}
    else:
        way = {0: BEFORE, .3: (.12, .12, -1.0, 20, 0, 3), .62: (.34, .25, -.80, 55, 0, 3), .95: PASSED, 9: PASSED}; lies = {0: (75, 3, 5), .5: (69, 12, 19), 1.0: (66, 16, 25), 2.3: (66, 16, 25), 2.8: (72, 6, 10), T: (73, 3, 5)}; pel = {0: (90, 0, 1), .8: (89, 2, 8), 2.3: (89, 2, 8), T: (90, 0, 1)}; look = {0: (.1, .05, -1.1), .5: (.45, .3, -.7), 1.4: (.55, .3, -.6), 1.9: (.7, .35, -.6), 2.3: (.7, .35, -.6), 2.8: (-.3, .8, -4), T: (-.3, .8, -4)}
        pat = laid(calm({0: (.5, .45, -.55), 1.80: (.56, .46, -.54), 1.96: (.64, .375, -.56), 2.08: (.58, .45, -.54), 2.24: (.64, .375, -.56), 2.45: (.50, .40, -.65), T: (.3, .2, -.9)}), (.95, -.1, -.2), (0, -1, 0), .5); L = [(0, top(.10)), (.12, top(.0)), (1.52, pat), (2.55, flat(.20, .03, -.92))]; R = [(0, top(-.17)), (.10, ground(-.10, .03, -1.0))]
    f = lambda d: on(calm(d) if once or len(d) == 1 else line(d, 'periodic')); one = lambda d: f(d if len(d) > 1 else {**d, T: d[0]}); trunk, pelvis = one(lies), one(pel)
    K = dict(t=u, hips=np.stack([0*u-.012*trunk[:, 2]/20, .094+.028*np.clip(trunk[:, 2]/20, 0, 2), 0*u], -1), trunk=trunk, pelvis=pelvis, look=on(calm({**look, 9: look[max(look)]})), held=np.zeros((n, 4), bool)); K['as'] = lain; K['tools'] = {'Bag': tuple(D(v, float) for v in zip(*[sack(calm(way))(x) for x in u]))}
    k = dict(name=name, span=T, kit='Bag', hold=dict(L=L, R=R), **(dict(once=True) if once else {})); k['seen'] = dict(Bag=(.72, 99) if what == 'take' else (-9, 1.52) if what == 'give' else (-9, 99)); hand = {}
    for s, side in (('L', 1), ('R', -1)):
        ankle, F = SPREAD[0 if s == 'L' else 1]; K['foot'+s] = (np.broadcast_to(D(ankle), (n, 3)), np.broadcast_to(F, (n, 4))); K['toe'+s] = K['foot'+s][1]; K['knee'+s] = np.broadcast_to(D([side, 0, .1]), (n, 3)); K['elbow'+s] = np.broadcast_to(D([side, -.25, .25]), (n, 3)); palm, H = 0, None; seen = np.zeros(n)
        for (_, g), w in zip(k['hold'][s], shares(k, s, t)): a, b = g(K, s, 0*u); palm = palm+a*w[:, None]; seen = seen+w; H = b if H is None else slerp(H, b, np.where(seen > 1e-9, w/np.maximum(seen, 1e-9), 0))
        K['hand'+s] = (palm, H)
    E = D([-.30, .055, -.735]); palm, H = K['handR']; reach = qrot(H, D([0, PALM, 0])); K['handR'] = (E+unit(palm-reach-E)*rig.forearm+reach, H); bow = np.zeros((n, 4))
    for _ in range(4):
        P, Q, _o = bodies(K, bow)
        for s, side in (('L', 1), ('R', -1)): K['knee'+s] = low(P[:, I['Leg'+s]], K['foot'+s][0], rig.leg, rig.shin, D([side, 0, 0]), .050)
        palm, H = K['handR']; wrist = palm-qrot(H, D([0, PALM, 0])); K['elbowR'] = E-(P[:, I['ArmR']]+wrist)/2
    P, Q, far = bodies(K, bow)
    if __name__ != 'bake': k['tells'] = dict(elbow=[P[:, I['ForearmR'], 1].min().round(3), P[:, I['ForearmR'], 1].max().round(3)], slides=np.ptp(P[:, I['ForearmR']], axis=0).round(2).tolist(), left=[P[:, I['ForearmL'], 1].min().round(3)], arms=[far['armL'].max().round(3), far['armR'].max().round(3), far['armR'].min().round(3)])
    k['made'] = (K, P, Q); return k

GATE, SILL = (-.45, 1.25), (-.42, .80)   # how far ahead of him the edge is and how high: a truck's open tailgate, the step of a carrier's door
def boarding(name, r, first):
    """Up into a truck with nothing to step on. Both palms on the open tailgate, a dip and a jump into straight arms, the knee on the boards beside the hand and the other boot past it, then up off that knee and in, bent under the canopy. first: that boot comes up without the knee being set down. His weight is on his hands for half of it."""
    j = lambda a: r.uniform(-a, a); z0, H = GATE; T = 1.5; k = dict(name=name, span=T, kit=None, props=True, way=lambda t: 0., over=(LEAD, LEAD+3, LEAD+int(.55*FPS), LEAD+int(T*FPS)))
    k['hips'] = calm({-9: (0, .90, .02), 0: (0, .90, .02), .20: (0, .79, .04), .34: (0, .93, -.03), .46: (.0, 1.17, -.12), .60: (.01, 1.44, -.24), .72: (.02, 1.60, -.36), .88: (.03, 1.70, -.52), 1.05: (.03, H+.56, -.72), 1.25: (.01, H+.70, -.92), T: (0, H+.76, -1.16), 99: (0, H+.76, -1.16)})
    k['trunk'] = calm({-9: (12, 0, 0), 0: (16, 0, 0), .20: (34, 0, 0), .34: (30, 0, 0), .46: (36, 0, 2), .60: (56, 0, 5), .72: (66, -4, 5), .90: (62, -6, 0), 1.05: (52, -4, -3), 1.25: (42, 2, 0), T: (36, 4, 0), 99: (36, 4, 0)}); k['pelvis'] = calm({-9: (6, 0, 0), 0: (8, 0, 0), .20: (24, 0, 0), .34: (14, 0, 0), .46: (18, 2, 6), .60: (34, 8, 10), .72: (44, 6, 4), .90: (40, -8, -4), 1.05: (30, -8, 0), 1.25: (24, 6, 0), T: (20, 6, 0), 99: (20, 6, 0)})
    k['look'] = calm({-9: (0, 1.3, -1.6), 0: (0, 1.25, -1.0), .5: (0, 1.3, -1.3), .9: (0, 1.4, -1.8), 1.2: (0, 1.9, -3.4), T: (0, 2.1, -4.2), 99: (0, 2.1, -4.2)})
    k['L'] = Boot((-9, .40, .12, .10, 4), (.98, 99, .15, z0-.42, 6, H), air={.52: (.17, .42, .22), .64: (.30, .86, .16), .76: (.36, 1.26, -.06), .88: (.28, 1.50, -.46)}, pitch={-9: 0, .16: 0, .30: -30, .40: -62, .56: -40, .76: -16, .90: 4, .98: 4, 1.04: 0, 1.40: -10, T: -24, 99: -24})
    if first: R = {.42: (-.15, .34, .12), .52: (-.28, .84, .05), .62: (-.34, 1.24, -.10), .74: (-.30, 1.40, -.24), .92: (-.24, 1.40, -.26), 1.08: (-.20, 1.42, -.50)}
    else: R = {.42: (-.14, .34, .16), .52: (-.22, .80, .10), .62: (-.26, 1.18, -.04), .72: (-.23, H+.085, -.20), .98: (-.23, H+.085, -.20), 1.10: (-.21, H+.20, -.44)}
    k['R'] = Boot((-9, .33, -.12, .16, -4), (1.28, 99, -.13, z0-.86, -4, H), air=R, pitch={-9: 0, .14: 0, .24: -30, .33: -62, .50: -50, .72: -84, .98: -84, 1.12: -50, 1.24: -6, 1.28: 4, 1.34: 0, 99: 0})
    k['kneeL'] = calm({-9: (.12, .1, -1), .42: (.12, .1, -1), .60: (.55, .35, -.8), .78: (.8, .7, -.5), .98: (.2, .5, -1), 99: (.1, .1, -1)}); k['kneeR'] = calm({-9: (-.12, .1, -1), .36: (-.15, .3, -1), .52: (-.5, .6, -.8), .72: (-.3, -.3, -1), .98: (-.3, -.3, -1), 1.14: (-.25, .4, -1), 99: (-.1, .1, -1)})
    for s, m, off in (('L', 1, .84+j(.02)), ('R', -1, 1.0+j(.02))):
        top = (.25*m, H+.012, z0-.07); hand = calm({-9: (.24*m, .95, -.30), 0: (.24*m, 1.12, -.36), .13: top, off: top, off+.14: (.27*m, H+.34, z0-.46), off+.34: (.23*m, H+.80, z0-.86), 99: (.22*m, H+.86, z0-1.12)}); k['hold'] = {**k.get('hold', {}), s: [(0, laid(hand, calm({-9: (0, .4, -.9), .13: (.25*m, 0, -1), off: (.25*m, 0, -1), off+.2: (0, .1, -1), 99: (0, .3, -.95)}), calm({-9: (-.2*m, -1, -.2), .13: (0, -1, 0), off: (0, -1, 0), off+.3: (-.8*m, -.6, 0), 99: (-.8*m, -.6, 0)}), .6))]}
    out = calm({-9: (.7, -.5, .4), .13: (.8, -.1, .6), .45: (.9, .2, .5), .8: (.9, .1, .5), 1.1: (.7, -.5, .4), 99: (.7, -.6, .3)}); k['elbowL'], k['elbowR'] = out, (lambda t: out(t)*[-1, 1, 1]); return k
def stepping(name, r, ducks):
    """Up on the sill of a carrier's rear door and through it in one stride: a hand on the frame, the leading boot on the sill, head and shoulders down before the rest of him comes up. ducks: the door is so low that he goes in with his back level."""
    j = lambda a: r.uniform(-a, a); z0, H = SILL; T = .9; low = .40 if ducks else .68; bow = 82 if ducks else 55; k = dict(name=name, span=T, kit=None, props=True, way=lambda t: 0., over=(LEAD, LEAD+2, LEAD+int(.30*FPS), LEAD+int(T*FPS)))
    k['hips'] = calm({-9: (0, .90, .04), 0: (0, .90, .02), .16: (.02, .88, -.06), .30: (-.01, .90, -.20), .46: (-.05, H+low-.24, -.38), .62: (-.04, H+low-.04, -.58), .78: (0, H+low, -.82), T: (.02, H+low, -1.02), 99: (.02, H+low, -1.02)})
    k['trunk'] = calm({-9: (14, 0, 0), 0: (18, 0, 0), .16: (30, 4, 0), .30: (bow*.72, 6, -2), .46: (bow, 4, -3), .62: (bow+2, 0, 0), .78: (bow, -4, 0), T: (bow-4, -4, 0), 99: (bow-4, -4, 0)}); k['pelvis'] = calm({-9: (7, 0, 0), 0: (9, 0, 0), .16: (14, 6, 4), .30: (bow*.36, 8, 5), .46: (bow*.55, 4, 0), .62: (bow*.62, -4, -3), .78: (bow*.6, -6, 0), T: (bow*.56, -4, 0), 99: (bow*.56, -4, 0)})
    k['look'] = calm({-9: (0, 1.0, -1.4), 0: (0, .9, -.9), .25: (0, .95, -1.1), .6: (0, 1.05, -2.2), T: (0, 1.15, -3), 99: (0, 1.15, -3)})
    k['R'] = Boot((-9, .04, -.12, .10, -4), (.30, 99, -.13, z0-.14, -4, H), air={.14: (-.15, .52, .02), .22: (-.16, .90, -.22)}, pitch={-9: -20, .04: -50, .18: -8, .26: 6, .30: 4, .36: 0, .74: -6, T: -34, 99: -34})
    k['L'] = Boot((-9, .46, .12, .02, 4), (.76, 99, .13, z0-.58, 4, H), air={.56: (.13, .62, -.16), .66: (.12, H+.17, -.52)}, pitch={-9: 0, .22: 0, .36: -28, .46: -62, .60: -48, .72: 0, .76: 5, .82: 0, 99: 0})
    k['kneeR'] = calm({-9: (-.12, .1, -1), .12: (-.2, .6, -1), .3: (-.25, .3, -1), 99: (-.2, .1, -1)}); k['kneeL'] = calm({-9: (.12, .1, -1), .46: (.12, .1, -1), .6: (.2, .5, -1), .78: (.2, .2, -1), 99: (.15, .1, -1)})
    side = (.46, H+.36, z0+.02); off = .48+j(.02); left = calm({-9: (.24, .95, -.26), 0: (.30, 1.02, -.28), .15: side, off: side, off+.2: (.30, H+.22, -1.02), 99: (.24, H+.24, -1.22)}); right = calm({-9: (-.22, .95, -.26), 0: (-.22, .96, -.28), .26: (-.26, H+.34, -.56), .5: (-.27, H+.20, -.82), T: (-.24, H+.24, -1.22), 99: (-.24, H+.24, -1.22)})
    k['hold'] = dict(L=[(0, laid(left, calm({-9: (0, .2, -1), .15: (.3, .5, -.8), off: (.3, .5, -.8), off+.2: (0, -.2, -1), 99: (0, -.2, -1)}), calm({-9: (-.6, -.8, 0), .15: (1, 0, .1), off: (1, 0, .1), off+.2: (-.6, -.8, 0), 99: (-.6, -.8, 0)}), .5))], R=[(0, laid(right, (0, -.1, -1), (.6, -.8, 0), .5))])
    k['elbowL'], k['elbowR'] = [.7, -.6, .3], [-.7, -.6, .3]; return k
OFF, FALLS, LEAPT = .34, .50, .70; STRIDE = .46   # when his boots leave the edge, how long he falls from a tailgate, how far out he comes down, and how long he is about the first stride
def leaping(name, r, low, lead):
    """Off a tailgate or out of a carrier's door, his rifle in both hands. He crouches at the edge, lets himself off it, reaches for the ground with his toes, gives way in ankles, knees and hips under all he carries and is off in the same movement. Heights here are over the line his boots fall along, which the game draws (the deck, then a free fall, then the ground). low: from under the roof of a carrier, one long stride down. lead: how much earlier one boot goes and lands."""
    j = lambda a: r.uniform(-a, a); G, F, D_ = (.22, .40, .62) if low else (OFF, FALLS, LEAPT); L = G+F; T = L+STRIDE; out = 1.0; deep = .70 if low else .58
    way = lambda t: -float(D_*np.clip((t-G)/F, 0, 1)+out*np.clip((t-L-.10)/(T-L-.10), 0, 2)**1.5); k = dict(name=name, span=T, kit=None, props=True, way=way, over=(LEAD, LEAD+int(G*FPS), LEAD+int(round(L*FPS)), LEAD+int(T*FPS)))
    k['hips'] = calm({-9: (0, .74 if low else .84, .10), 0: (0, .74 if low else .84, .10), G*.55: (0, .70, .10), G-.05: (0, .68, .02), G+.03: (-.01, .74, -.10), G+F*.5: (-.01, .88, -D_*.5-.06), L-.05: (0, .89, -D_+.02), L+.01: (0, .86, -D_-.01), L+.13: (.01, deep, -D_-.05), L+.22: (.01, deep+.02, -D_-.14), T-.08: (0, .80, -D_-out*.72-.05), T: (0, .84, -D_-out-.04), 99: (0, .84, -D_-out-.04)})
    bow = 48 if low else 20; k['trunk'] = calm({-9: (bow, 0, 0), 0: (bow, 0, 0), G*.6: (bow+16, 0, 0), G: (bow+14, 3*lead, 0), G+F*.55: (18, 4*lead, 2), L: (22, 0, 0), L+.14: (47, -3, 0), L+.24: (44, -4, 0), T: (24, 4, 0), 99: (24, 4, 0)}); k['pelvis'] = calm({-9: (bow*.5, 0, 0), 0: (bow*.5, 0, 0), G*.6: (bow*.5+12, 0, 0), G: (bow*.5+4, 6*lead, 0), G+F*.55: (6, 8*lead, 3), L: (12, 5*lead, 0), L+.14: (30, 2, 0), L+.24: (28, -4, 0), T: (14, -8, 0), 99: (14, -8, 0)})
    k['look'] = calm({-9: (0, .1, -2.2), 0: (0, -.1, -1.8), G: (0, -.5, -1.5), G+F*.6: (0, -.1, -1.6-D_), L+.05: (0, .3, -2.2-D_), L+.26: (0, 1.0, -3.6-D_), T: (0, 1.45, -6-D_), 99: (0, 1.45, -7-D_)})
    a = .16*lead; late = .07*lead; near = .10*lead
    k['R'] = Boot((-9, G-.03-a, -.12, .10, -6), (L, L+.13, -.14, -D_-.10-near, -9), (L+.38, 99, -.11, -D_-out+.02, -4), air={G+F*.35: (-.14, .19, -.30-near), G+F*.75: (-.15, .13, -D_-.06-near), L+.25: (-.13, .28, -D_-.34)}, pitch={-9: 0, G-.20-a: 0, G-.03-a: -34, G+F*.4: -26, L-.02: -13, L+.05: 0, L+.13: -28, L+.30: 2, L+.38: 6, L+.44: 0, 99: 0})
    k['L'] = Boot((-9, G+.02, .12, .08, 6), (L+late, L+.36, .14, -D_+.10+near, 9), (T+.25, 99, .11, -D_-out-1.0, 4), air={G+F*.4: (.14, .21, -.12), G+F*.8: (.15, .14, -D_+.12+near)}, pitch={-9: 0, G-.16: 0, G+.02: -40, G+F*.5: -32, L+late-.02: -15, L+late+.05: 0, L+.18: 0, L+.36: -46, T+.2: 0, 99: 0})
    def fist_at(p, u):
        def f(K, s, by): c = K['hips']+qrot(euler(*(K['pelvis']*.45+K['trunk']*.55).T), D([0, .23, 0])); q = euler(*K['trunk'].T); return c+qrot(q, D(p)), fist(qrot(q, unit(D([.42, .10, -.90]))), qrot(q, unit(D(u))))
        f.tool, f.shut = None, False; return f
    k['hold'] = dict(R=[(0, fist_at([-.10, -.06, -.27], [-.2, .5, -.8]))], L=[(0, fist_at([.06, -.02, -.55], [-.8, .5, .2]))]); k['elbowL'], k['elbowR'] = [.5, -.8, .2], [-.5, -.8, .2]
    k['kneeR'], k['kneeL'] = [-.20, .1, -1], [.20, .1, -1]; return k
BENCH, SOLES = .546, -.50   # his hips over the floor of the bed when he sits on its bench, and how far ahead of them his ankles are
def riding(name, r, a):
    """On the bench of a truck, his rifle upright between his boots with the left hand round it. knees: bent forward, his right forearm on his thigh. holds: upright, the right hand round the edge of the bench beside him, looking to both sides. strap: he pulls at his chin strap and has the hand back on his thigh. out: he turns and looks out over the side."""
    j = lambda x: r.uniform(-x, x); T = dict(knees=6.4, holds=7.2, strap=5.2, out=6.0)[a]+j(.4); k = dict(name=name, span=T, kit=None, props=True, once=True); up = lambda t: float(np.interp(t, (.5, 1.3, T-1.5, T-.6), (0, 1, 1, 0))); w = lambda t: (lambda x: x*x*(3-2*x))(up(t)); nod = lambda t: 1.2*np.sin(2.1*t+1)*w(t)
    lean = {'knees': (36, 3, 5), 'holds': (3, -4, 0), 'strap': (10, 0, 0), 'out': (4, -26, -4)}[a]; k['hips'] = lambda t: (0, BENCH, 0); k['trunk'] = lambda t: D([12, 0, 0.])+(D(lean)-[12, 0, 0])*w(t)+[nod(t), 0, 0]; k['pelvis'] = lambda t: D([0, 0, 0.])
    eyes = dict(knees={0: (0, 1.1, -3), 1.4: (.1, .3, -1.6), 3.4: (.2, .35, -1.7), 4.3: (1.6, .9, -2.2), T: (0, 1.1, -3)}, holds={0: (0, 1.1, -3), 1.5: (-2.6, 1.2, -2.0), 3.2: (-2.7, 1.2, -1.7), 4.6: (2.6, 1.2, -1.9), 5.8: (2.2, 1.1, -2.3), T: (0, 1.1, -3)}, strap={0: (0, 1.1, -3), 1.6: (.2, 1.5, -2.6), 3.2: (-.3, 1.4, -2.8), T: (0, 1.1, -3)}, out={0: (0, 1.1, -3), 1.4: (-3, 1.1, -.6), 3.2: (-3, 1.0, .5), 4.3: (-3, 1.2, -1.0), T: (0, 1.1, -3)})[a]; k['look'] = calm({-9: (0, 1.1, -3), **eyes, 99: (0, 1.1, -3)})
    for s, m in (('L', 1), ('R', -1)): k[s] = Boot((-9, 99, .20*m, SOLES+(.05 if s == 'R' and a in ('holds',) else 0), 10*m))
    k['kneeL'], k['kneeR'] = [.3, .6, -1], [-.3, .6, -1]; thigh = (-.17, BENCH+.08, -.30); to = dict(knees=(-.08, BENCH+.09, -.47), holds=(-.31, BENCH-.10, .0), strap=(-.05, BENCH+.555, -.155), out=(-.17, BENCH+.08, -.24))[a]; laps = lambda b, c: (lambda t: D(b)+(D(c)-D(b))*w(t))
    if a == 'strap': laps = lambda b, c: (lambda t: D(b)+(D(c)-D(b))*float(eased(t, .8, 1.5)*(1-eased(t, 3.0, 3.8)))+([0, .008*np.sin(9*t)*float(t > 1.5)*float(t < 3), 0] if len(b) == 3 and b is thigh else [0, 0, 0]))
    ways = dict(knees=((.35, -.55, -.8), (-.35, -.8, .45)), holds=((-.25, -.95, -.25), (1, -.2, 0)), strap=((.75, .62, .1), (.1, .25, 1)), out=((-.1, -.25, -1), (0, -1, .2)))[a]
    k['hold'] = dict(L=[(0, laid((.095, .60, -.40), (-.7, .25, -.6), (-.65, -.1, .75), .5, True))], R=[(0, laid(laps(thigh, to), laps((.12, -.25, -1), ways[0]), laps((0, -1, .2), ways[1]), .6))]); k['elbowL'] = [.8, -.6, .3]; k['elbowR'] = laps((-.8, -.5, .35), (-.75, -.5, .5) if a != 'strap' else (-.7, -.75, .1)); return k
def movement(name):
    f, seed = WAYS[name]; r = np.random.default_rng(700+seed); return f(name, r)
WAYS = {}
def way(kind, *makes): WAYS.update({f'{kind}-{n}': (m, len(WAYS)*7+n) for n, m in enumerate(makes)})
for kind, out in (('dig', BANK), ('scoop', HEAP)): way(kind, *(lambda name, r, a=a, out=out: stroke(name, a, out, r, UP) for a in (STAB, FOOT, STABS, SHOVE)))
way('scrape', *(lambda name, r, a=a: stroke(name, a, FLICK, r, LOW_UP) for a in (SCRAPE, RAKE))); way('dig_rest', lambda n, r: breather(n, r, 'wipe'), lambda n, r: breather(n, r, 'lean'))
way('hammer', lambda n, r: hammering(n, r, STOOD, (.7, 1, 1), False), lambda n, r: hammering(n, r, STOOD, (.8, 1, 1, .95), False), lambda n, r: hammering(n, r, STOOD, (.75, 1), True))
way('hammer_low', lambda n, r: hammering(n, r, DOWN, (.65, .95, 1), False), lambda n, r: hammering(n, r, DOWN, (.8, 1, 1, .95), False), lambda n, r: hammering(n, r, DOWN, (.6, 1), True))
way('bag', *(lambda n, r, h=h: bagging(n, r, h) for h in (.08, .45, .85, 1.15))); way('tie', tying); way('wire', hauling, lambda n, r: wiring(n, r, 'lay')); way('wire_low', lambda n, r: wiring(n, r, 'pass'))
way('tow', lambda n, r: towing(n, r, False, ((LIFT+.25, LIFT+1.35, 1),), 16), lambda n, r: towing(n, r, True, ((LIFT+1.5, LIFT+2.6, -1),), 16)); way('handle', *(lambda n, r, a=a: handling(n, r, a) for a in ('heave', 'turn', 'pick'))); way('mine', *(lambda n, r, a=a: mining(n, r, a) for a in ('open', 'cover', 'feel'))); way('wrench', lambda n, r: wrenching(n, r, False), lambda n, r: wrenching(n, r, False, 2)); way('wrench_low', lambda n, r: wrenching(n, r, True), lambda n, r: wrenching(n, r, True, 2))
way('rope', lambda n, r: roping(n, r, 'close'), lambda n, r: roping(n, r, 'wide'))
way('pivot', lambda n, r: rounding(n, r, SPREAD, ''), lambda n, r: rounding(n, r, DRAWN, 'R'))
way('stair_up', lambda n, r: flight(n, r, True, True), lambda n, r: flight(n, r, True, False)); way('stair_down', lambda n, r: flight(n, r, False, True), lambda n, r: flight(n, r, False, False))
WAYS['probe-0'] = WAYS.pop('mine-2')   # feeling for a mine is work of its own: the man who clears a field does it, the one who lays it digs in and covers
way('evade_roll', lambda n, r: tumbling(n, r, False), lambda n, r: tumbling(n, r, True))
# Whoever builds for a minute or two needs more than three things to do. They stand at the end, so that the ones before keep their dice.
WAYS.update({f'handle-{3+i}': (lambda n, r, a=a: busied(n, r, a), len(WAYS)*7+i) for i, a in enumerate(HANDS)}); WAYS['tie-1'] = (lambda n, r: tying(n, r, True), len(WAYS)*7); WAYS['tie-2'] = (scooping, len(WAYS)*7)
WAYS.update({f'bag-{4+i}': (lambda n, r, a=a: bagging(n, r, *a), len(WAYS)*7+i) for i, a in enumerate(((.08, 'tread'), (.45, 'shove'), (.85, 'shove'), (1.15, 'shove')))})
WAYS.update({f'hoist-{i}': (lambda n, r, a=a: hoisting(n, r, a), len(WAYS)*7+i) for i, a in enumerate((False, True))})
WAYS.update({f'mend-{i}': (lambda n, r, a=a: mending(n, r, a), len(WAYS)*7+i) for i, a in enumerate(('press', 'pack', 'twist', 'wind', 'watch'))})
WAYS.update({f'over-{i}': (lambda n, r, a=a: tumbling(n, r, a, True), len(WAYS)*7+i) for i, a in enumerate((False, True))})
WAYS.update({f'lower-{i}': (lambda n, r, a=a: lowering(n, r, a), len(WAYS)*7+i) for i, a in enumerate((False, True))})
WAYS.update({f'wire-{2+i}': (lambda n, r, a=a: wiring(n, r, a), len(WAYS)*7+i) for i, a in enumerate(('hook', 'shake'))}); WAYS.update({f'wire_low-{1+i}': (lambda n, r, a=a: wiring(n, r, a), len(WAYS)*7+i) for i, a in enumerate(('press', 'draw'))}); WAYS.update({f'{a}-3': (lambda n, r, b=b: easing(n, r, b), len(WAYS)*7+i) for i, (a, b) in enumerate((('hammer', STOOD), ('hammer_low', DOWN)))})
WAYS.update({f'raise-{i}': (lambda n, r, a=a: barred(n, r, a), len(WAYS)*7+i) for i, a in enumerate(('ram', 'heave', 'firm', 'round', 'prise'))})
WAYS.update({n: (lambda n, r, a=a: serving(n, r, a), len(WAYS)*7+i) for i, (n, a) in enumerate((('feed_take-0', 'take'), ('feed_hold-0', 'caps'), ('feed_hold-1', 'far'), ('feed_hold-2', 'look'), ('feed_give-0', 'give')))})
WAYS.update({n: (lambda n, r, a=a: serving_low(n, r, a), len(WAYS)*7+i) for i, (n, a) in enumerate((('feed_low_take-0', 'take'), ('feed_low_hold-0', 'caps'), ('feed_low_hold-1', 'far'), ('feed_low_hold-2', 'look'), ('feed_low_give-0', 'give')))})
WAYS.update({f'board-{i}': (lambda n, r, a=a: boarding(n, r, a), len(WAYS)*7+i) for i, a in enumerate((False, True))}); WAYS.update({n: (lambda n, r, a=a: stepping(n, r, a), len(WAYS)*7+i) for i, (n, a) in enumerate((('board_step-0', False), ('board_duck-0', True)))})
WAYS.update({n: (lambda n, r, a=a: leaping(n, r, *a), len(WAYS)*7+i) for i, (n, a) in enumerate((('leap-0', (False, 0)), ('leap-1', (False, 1)), ('leap_low-0', (True, 1))))})
WAYS.update({f'ride-{i}': (lambda n, r, a=a: riding(n, r, a), len(WAYS)*7+i) for i, a in enumerate(('knees', 'holds', 'strap', 'out'))})
WAYS.update({f'unload-{i}': (lambda n, r, a=a: unloading(n, r, *a), len(WAYS)*7+i) for i, a in enumerate(((0, ((2.7, 3.8, 1),), 12), (1, ((3.2, 4.3, -1),), 12)))})
WAYS.update({f'mend_low-{i}': (lambda n, r, a=a: mending_low(n, r, a), len(WAYS)*7+i) for i, a in enumerate(('press', 'pack', 'twist', 'wind', 'watch'))}); WAYS['aside-0'] = (aside, len(WAYS)*7)

def held(k, q, P, Q):
    """Each tool's place, turn and whether it is there. The strand runs along X to his left fist, every other tool along Y."""
    t = q['t']; on = lambda a: (lambda x, y: ((t >= x) & (t <= y)).astype(float))(*k['seen'][a]) if a in k.get('seen', {}) else np.ones(len(t)); return {a: (o, m2q(np.stack([up, np.cross(z, up), z] if a == 'Strand' else [np.cross(up, z), up, z], -1)), on(a)) for a, (o, up, z) in q['tools'].items()}
KITS = dict(None_=0, Spade=1, Mallet=2, Wrench=3, Stake=4, Picket=5, Bag=6, Strand=7); BOTH = ('dig', 'scoop', 'scrape', 'dig_rest', 'hammer', 'hammer_low', 'bag')   # those are made for left-handed men too
def taken(name):
    """What bake.py reads: the pose, the boots that stand, which hands are on the tool and which are closed, what he has, and where that is and how it is turned, seen from the hand that leads as long as it holds it, or the other, or the ground he works on."""
    k = movement(name); q, P, Q = solved(k); t = q['t']; n = len(t); Q = continuous(Q); pose = np.zeros((n, 37, 7)); pose[..., :3] = rig.offset; pose[:, 0, :3] = P[:, 0]
    for i, a in enumerate(rig.parents): pose[:, i, 3:] = Q[:, i] if a < 0 else qmul(qinv(Q[:, a]), Q[:, i])
    own, kit = k['kit'], KITS.get(k['kit'], 0); says = lambda f: np.stack([sum((w for w, (_, g) in zip(shares(k, s, t), k['hold'][s]) if f(g)), np.zeros(n)) > .97 for s in 'LR'], -1); on, shut = says(lambda g: kit and g.tool == own), says(lambda g: g.shut); shut = k.get('shut', shut); tool = np.zeros((n, 6)); there = np.zeros(n, bool)
    if kit:
        at, turn, seen = held(k, q, P, Q)[own]; there = seen > 0; frame = np.where(on[:, 1], 0, np.where(on[:, 0], 1, 2)); w = 0*tool
        for f, (p0, q0) in enumerate(((P[:, I['HandR']], Q[:, I['HandR']]), (P[:, I['HandL']], Q[:, I['HandL']]), (0*at, np.broadcast_to(D([0, 0, 0, 1.]), turn.shape)))): m = frame == f; tool[m] = np.concatenate([qrot(qinv(q0), at-p0), rotvec(qmul(qinv(q0), turn))], -1)[m]
        for i in range(1, n):   # the same turn, written so that it runs on from the frame before
            a = np.linalg.norm(tool[i, 3:]); other = tool[i, 3:]*(1-2*np.pi/max(a, 1e-9))
            if frame[i] == frame[i-1] and np.linalg.norm(other-tool[i-1, 3:]) < np.linalg.norm(tool[i, 3:]-tool[i-1, 3:]): tool[i, 3:] = other
        gone = np.flatnonzero(np.linalg.norm(np.diff(at, axis=0), axis=-1) > .25); there[gone+1] = False   # he puts one down and takes another
    second = [a for a in ('Stake', 'Picket') if a in q['tools'] and a != own]; what = there*kit+8*(KITS[second[0]]-3 if second else 0); b = LEAD+int(round(k.get('until', k['span'])*FPS)); z = dict(pose=pose, held=q['held'], palms=np.concatenate([on, shut], -1), kit=what, tool=tool*there[:, None], work=D([LEAD, b])); z.update(way=k['ways'] if 'ways' in k else D([(0, k['way'](x), 0) for x in t])) if {'way', 'ways'} & set(k) else None; z.update(over=D(k['over'])) if 'over' in k else None; return name, z
def turned(z):
    """The same movement with left and right changed over."""
    swap = D([rig.i[b[:-1]+'R'] if b[-1] == 'L' and b[:-1]+'R' in rig.i else rig.i[b[:-1]+'L'] if b[-1] == 'R' and b[:-1]+'L' in rig.i else i for i, b in enumerate(rig.bones)]); m, r = D([-1., 1, 1]), D([1., -1, -1, 1]); pose = z['pose'][:, swap].copy(); pose[..., :3] *= m; pose[..., 3:] *= r
    return dict(z, pose=pose, held=z['held'][:, [2, 3, 0, 1]], palms=z['palms'][:, [1, 0, 3, 2]], tool=z['tool']*D([-1., 1, 1, 1, -1, -1]), **({'way': z['way']*D([-1., 1, -1, 1])[:z['way'].shape[1]]} if 'way' in z else {}))
def clips(folder, only=()):
    from multiprocessing import Pool; os.makedirs(folder, exist_ok=True)
    with Pool(14) as pool: made = pool.map(taken, [n for n in WAYS if not only or n.rsplit('-', 1)[0] in only], 1)
    for name, z in made:
        kind, i = name.rsplit('-', 1); np.savez(f'{folder}/{name}.npz', left=False, **z)
        if kind in BOTH: np.savez(f'{folder}/{kind}_left-{i}.npz', left=True, **turned(z))
        if 'way' in z or 'over' in z: np.savez(f'{folder}/{kind}-{int(i)+sum(n.startswith(kind+chr(45)) for n in WAYS)}.npz', left=False, **turned(z))   # a way goes with either side
        print(name, len(z['pose']), 'reach', '%.2f' % np.abs(z['tool']).max(), 'step', '%.2f' % (np.abs(np.diff(z['tool'], axis=0)).max()))
def checked(name): k = movement(name); solved(k, True)
if __name__ == '__main__' and sys.argv[1] == 'clips': clips(sys.argv[2], sys.argv[3:])
if __name__ == '__main__' and sys.argv[1] == 'check':
    from multiprocessing import Pool; names = sys.argv[2:] or list(WAYS)
    with Pool(min(len(names), 14)) as pool: pool.map(checked, names)
