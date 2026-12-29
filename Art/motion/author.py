"""Poses set by hand at the moments that matter; the generator finds the movement between them. For work the spade, the mallet
or the thing he handles is placed and his body fitted to it. For firing his boots, knee, hips and the rifle are placed.
author.py stances|keys DIR writes the key poses of every take as NPZ beside a jobs.json for generate.py --jobs. crossing.py uses body() for ways over a wall."""
import sys, os, json, zlib
from body import *
from scipy.optimize import least_squares
rig = Rig(); I = rig.i; FPS = 30
X, Y, Z = D([1., 0, 0]), D([0, 1., 0]), D([0, 0, 1.]); PALM = .072; GRIP = np.radians(25)
SPADE, HANDS, HEAD = .724, .345, .278   # top palm to the tip of the blade, palm to palm, palm to the head of the mallet

def shaft(el, az): el, az = np.radians(el), np.radians(az); return D([-np.sin(az)*np.cos(el), np.sin(el), np.cos(az)*np.cos(el)])
def euler(lean, turn, tilt):
    """Forward, to his left, towards his left shoulder; degrees."""
    return qmul(qmul(about(Y, np.radians(-turn)), about(X, np.radians(-lean))), about(Z, np.radians(tilt)))
def hold(d, forearm):
    """A fist round a shaft that leaves it at the thumb along d, with the wrist as straight as that allows."""
    s, c = np.sin(GRIP), np.cos(GRIP); u = unit(forearm-d*(forearm@d)); y = s*d+c*u; z = c*d-s*u; return axes(np.cross(y, z), y, z)

def body(k):
    """World positions and turns for a key: hips, trunk, feet, palms, what he looks at."""
    p, q = np.zeros((37, 3)), np.zeros((37, 4)); q[:, 3] = 1
    def put(b, turn): i = I[b]; a = rig.parents[i]; p[i] = p[a]+qrot(q[a], rig.offset[i]); q[i] = turn
    lean, twist, tilt = k['trunk']; p[0] = k['hips']; low = k.get('low', .4); pelvis = k.get('pelvis', (lean*low, twist*.25, tilt*.3)); q[0] = euler(*pelvis)
    put('Spine', euler(*(D(pelvis)*.45+D([lean, twist, tilt])*.55)) if 'pelvis' in k else euler(lean*(low+(1-low)*.5), twist*.6, tilt*.7)); put('Chest', euler(lean, twist, tilt)); chest = q[I['Chest']]
    put('Neck', chest); eye = p[I['Neck']]+D([0, .12, 0])
    to = unit(D(k['look'])-eye); el, az = np.degrees(np.arcsin(-to[1])), np.degrees(np.arctan2(to[0], -to[2])); gap = lambda v, m: m*np.tanh(v/m)
    el, az = lean+gap(el-lean, 38), twist+gap(az-twist, 60); q[I['Neck']] = slerp(chest, euler(el, az, 0), .5); put('Head', euler(el, az, tilt*.2))
    for s, side in (('L', 1), ('R', -1)):
        put('Leg'+s, q[0]); put('Clavicle'+s, qmul(chest, rig.tee['Clavicle'+s]))
        ankle, foot = k['foot'+s]; hip = p[I['Leg'+s]]; knee, end = bend(hip, D(ankle, float), rig.leg, rig.shin, D(k['knee'+s], float)); x = unit(np.cross(end-knee, knee-hip)); x = x if k.get('hinged') else x*np.sign(x@qrot(q[0], X))
        q[I['Leg'+s]] = limb(x, knee-hip); p[I['Shin'+s]] = knee; q[I['Shin'+s]] = limb(x, end-knee); p[I['Foot'+s]] = end; F = euler(-foot[0], foot[1], 0); q[I['Foot'+s]] = qmul(F, rig.tee['Foot'+s]); put('Toe'+s, qmul(euler(min(0, -foot[0])*0, foot[1], 0) if foot[0] < -10 else F, rig.tee['Toe'+s]))
        palm, along = k['hand'+s]; palm = D(palm, float); pole = D(k.get('elbow'+s, [.5*side, -.8, .45])); c = I['Clavicle'+s]; top = p[c]+qrot(q[c], rig.offset[I['Arm'+s]])
        reach = palm-top; more = np.clip(np.linalg.norm(reach)-.5, 0, .16)/.16*.32; axis = np.cross(top-p[c], reach); q[c] = qmul(about(unit(axis), more), q[c]) if more > 0 else q[c]; put('Arm'+s, q[c]); top = p[I['Arm'+s]]
        turn = qmul(chest, rig.tee['Hand'+s]); wrist = palm-qrot(turn, D([0, PALM, 0]))
        for _ in range(6):
            elbow, end = bend(top, wrist, rig.arm, rig.forearm, pole); f = unit(end-elbow)
            turn = hold(unit(D(along, float)), f) if along is not None else limb(qrot(qmul(chest, rig.tee['Hand'+s]), X), f); wrist = palm-qrot(turn, D([0, PALM, 0]))
        x = unit(np.cross(elbow-top, end-elbow)); q[I['Arm'+s]] = limb(x, elbow-top); p[I['Forearm'+s]] = elbow; q[I['Forearm'+s]] = limb(x, end-elbow); p[I['Hand'+s]] = end; q[I['Hand'+s]] = turn
    return p, q

def fit(k, far=(.50, .42)):
    """Bend, turn and tip the trunk so that both arms can work, staying near what was asked."""
    want = D(k['trunk'], float)
    def off(v):
        t = dict(k, trunk=v[:3], hips=D(k['hips'], float)+[0, v[3]*.01, -v[4]*.01]); p, _ = body(t); out = []
        for s, f in zip('LR', far):
            r = np.linalg.norm(D(k['hand'+s][0])-p[I['Arm'+s]]); out.append(max(r-f, 0)*60+min(r-.27, 0)*40)
        return out+list((v[:3]-want)/[9, 12, 9])+list(v[3:]/[3, 4])
    v = least_squares(off, np.concatenate([want, [0, 0]]), diff_step=1e-3, max_nfev=7).x; return dict(k, trunk=v[:3], hips=D(k['hips'], float)+[0, v[3]*.01, -v[4]*.01])

def spade(tip, el, az):
    a = shaft(el, az); tip = D(tip, float); return dict(handR=(tip+a*SPADE, -a), handL=(tip+a*(SPADE-HANDS), -a), tool=(tip+a*SPADE, tip))

STAND = dict(footL=([.20, .095, -.16], (0, 14)), footR=([-.21, .095, .16], (0, -34)), kneeL=[.35, 0, -1.], kneeR=[-.75, 0, -.7])
KNEEL = dict(footL=([.17, .095, -.36], (0, 8)), footR=([-.13, .118, .43], (-62, -8)), kneeL=[.18, .1, -1.], kneeR=[-.12, -1., -.25])

def dig(rng, kneel):
    """Strokes with a short spade: up, in, his weight on it, broken loose, lifted, thrown aside, back. A pause to look up."""
    base = KNEEL if kneel else STAND; tall = -.27 if kneel else 0; near = .10 if kneel else 0; keys, marks = [], []; t = .1; n = 0
    def key(t, tip, el, az, high, ahead, trunk, look): keys.append((t, fit(dict(base, hips=[rng.normal(0, .008), high+(tall if high+tall > .4 else tall), -ahead], trunk=trunk, look=look, low=.45, **spade(tip, el, az)))))
    while t < 8.4:
        x, z = .05+rng.normal(0, .035), -.72+near+rng.normal(0, .03); w = rng.uniform(.9, 1.12); e = rng.normal(0, 3); spot = [x, 0, z]; far = rng.uniform(.9, 1.12)
        if n == 2:   # straight for a moment, the blade on the ground, a look round
            side = rng.choice([-1, 1]); key(t, [x+.03, .02, z+.04], 72, 10, .86, 0, [24, 0, 0], [side*1.5, 1.2, -3]); key(t+.9, [x+.03, .02, z+.04], 74, 10, .87, 0, [21, side*9, 0], [side*3, 1.3, -2.4]); t += 1.7
        key(t, [x, .28, z+.03], 48+e, 15, .79, .04, [44, 0, 4], spot)
        if rng.random() < .4:   # a stab or two to loosen it
            for _ in range(rng.integers(1, 3)): key(t+.24, [x, .30, z+.03], 60+e, 12, .80, .04, [40, 0, 3], spot); key(t+.42, [x+rng.normal(0, .03), -.05, z-.01], 62+e, 12, .74, .06, [53, -3, 6], spot); marks.append(('EarthIn', t+.40)); t += .52*w
        key(t+.32*w, [x, .44, z+.05], 65+e, 12, .82, .03, [37, 0, 2], spot); key(t+.52*w, [x, -.02, z], 66+e, 12, .74, .06, [51, -4, 7], spot); marks.append(('EarthIn', t+.50*w))
        key(t+.74*w, [x, -.15, z-.02], 62+e, 13, .68, .08, [58, -6, 9], spot); key(t+1.06*w, [x, -.10, z+.02], 36+e, 16, .70, .03, [56, -3, 8], spot)
        key(t+1.38*w, [x+.05, .27, z], 15, 20, .77, .02, [46, 6, 4], [x+.1, .3, z]); key(t+1.64*w, [.62*far, .50, -.56+near], 6, 62, .80, .03, [36, 34, 0], [1.1, .3, -1.0]); marks.append(('EarthOut', t+1.66*w))
        key(t+1.84*w, [.70*far, .47, -.44+near], 5, 70, .80, .03, [36, 39, 0], [1.2, .1, -.9]); t += 2.28*w; n += 1
    return keys, marks

def hammer(rng):
    """On a knee, a stake in the left hand, the mallet in the right: five or six blows, then a look at it."""
    keys, marks = [], []; t = .1; n = 0; sx, sz = rng.normal(0, .02), -.60+rng.normal(0, .02); top = .40
    def key(t, head, d, high, ahead, trunk, look, left): d = unit(D(d, float)); palm = D(head, float)-d*HEAD; keys.append((t, fit(dict(KNEEL, hips=[0, high, -ahead], trunk=trunk, look=look, low=.3, handR=(palm, d), handL=left, elbowR=[-.8, -.5, .5], elbowL=[.7, -.7, .1], tool=(palm, palm+d*HEAD)), (.5, .46))))
    while t < 7.2:
        at = [sx, top, sz]; left = ([sx+.015, top-.13, sz+.015], [0, 1, 0]); w = rng.uniform(.92, 1.1); up = rng.uniform(.88, 1.05)
        if n and n % 5 == 0:   # is it firm? he shakes it, sets it straight
            key(t, [sx-.24, .52, sz+.12], [.2, .35, -.9], .535, .02, [27, 4, 0], at, left); key(t+.4, [sx-.26, .50, sz+.14], [.2, .3, -.9], .53, .03, [31, 8, 2], at, ([sx+.035, top-.10, sz-.01], [.12, 1, 0])); key(t+.75, [sx-.26, .50, sz+.14], [.2, .3, -.9], .53, .03, [31, 8, 2], at, ([sx-.005, top-.10, sz+.02], [-.1, 1, .05])); t += 1.15
        key(t, [sx-.05, top+.14, sz+.04], [.3, .25, -.9], .54, .02, [25, 3, 0], at, left); key(t+.30*w, [-.20, 1.02*up, -.36], [.12, .75, -.62], .55, 0, [16, -6, -4], at, left); key(t+.48*w, [-.21, 1.13*up, -.20], [.12, .92, .30], .555, 0, [13, -9, -5], at, left)
        key(t+.66*w, [sx, top+.02, sz], [.28, -.08, -.95], .53, .03, [30, 7, 3], at, left); marks.append(('Hammer', t+.65*w)); key(t+.80*w, [sx-.02, top+.05, sz+.01], [.28, .05, -.95], .532, .03, [29, 6, 2], at, left); top = max(.30, top-.012); t += 1.02*w; n += 1
    return keys, marks

def handle(rng):
    """On a knee at something knee-high in front of him: grips it, pulls, twists, leans on it, fetches the next piece."""
    keys, marks = [], []; t = .1; last = None
    def key(t, l, r, high, ahead, trunk, look): keys.append((t, fit(dict(KNEEL, hips=[0, high, -ahead], trunk=trunk, look=look, low=.35, handL=(l, None), handR=(r, None), elbowL=[.8, -.55, .3], elbowR=[-.8, -.55, .3]), (.47, .47))))
    c = D([0, .44, -.60]); j = lambda v: D(v)+rng.normal(0, .015, 3)
    while t < 7.3:
        kind = rng.choice([x for x in ('pull', 'press', 'twist', 'fetch') if x != last]); last = kind; w = rng.uniform(.9, 1.15)
        if kind == 'pull': key(t, j(c+[.12, .02, 0]), j(c+[-.12, .02, 0]), .53, .03, [30, 0, 0], c); key(t+.38*w, j(c+[.11, .13, .16]), j(c+[-.12, .15, .17]), .545, -.02, [20, 0, 0], c); key(t+.85*w, j(c+[.12, .05, .03]), j(c+[-.12, .04, .02]), .53, .02, [28, 3, 0], c); marks.append(('Handle', t)); t += 1.15*w
        elif kind == 'press':
            for _ in range(2): key(t, j(c+[.10, .10, .02]), j(c+[-.10, .10, .02]), .545, .02, [25, 0, 0], c); key(t+.26*w, j(c+[.10, -.04, 0]), j(c+[-.10, -.04, 0]), .52, .06, [36, 0, 0], c); marks.append(('Handle', t+.22*w)); t += .62*w
        elif kind == 'twist':
            for a in (0, 1, 2): s = .09*(-1)**a; key(t, j(c+[.09, .04+s*.6, -.02]), j(c+[-.08, .04-s*.6, .02]), .535, .03, [29, 6*(-1)**a, 0], c); t += .42*w
            marks.append(('Handle', t-.4*w)); t += .1
        else: key(t, j(c+[.08, .03, 0]), j(c+[-.20, .0, .1]), .53, .02, [28, -6, -3], [-.4, .2, -.4]); key(t+.45*w, j(c+[.07, .03, 0]), j([-.46, .17, -.38]), .515, .01, [36, -22, -10], [-.5, 0, -.4]); key(t+1.0*w, j(c+[.08, .04, 0]), j(c+[-.08, .10, .02]), .535, .03, [28, -2, 0], c); marks.append(('Handle', t+.45*w)); t += 1.4*w
    return keys, marks

# ---- fighting stances. He fires along -z; angles are degrees to the right of that line.
def way(a): a = np.radians(a); return D([-np.sin(a), 0, -np.cos(a)])
def armed(k, chest, lean, up=0, low=0):
    """The butt in his right shoulder, or a little under it with the muzzle down: both palms follow the rifle."""
    k = dict(k, trunk=(lean, -chest, 0)); p, q = body(dict(k, handL=([.2, 1, -.4], None), handR=([-.2, 1, -.3], None))); c = I['Chest']; line = D([.12*low, np.sin(np.radians(up-38*low)), -np.cos(np.radians(up-38*low))]); line = unit(line)
    butt = p[c]+qrot(q[c], D([-.145+.03*low, .15-.07*low, -.10])); return dict(k, handR=(butt+line*.25-[0, .055, 0], [0, .94, -.34]), handL=(butt+line*.58+[.015, -.03, 0], line), elbowR=[-.6, -.75, .15], elbowL=[.35, -1, .05], tool=(butt, butt+line*.86))
def upright(r):
    """Standing to fire: left boot in front, both flat, knees soft, hips turned to the right of the rifle. Returns the pose with a given shift of his weight."""
    turned, wide, deep, high = r.uniform(15, 36), r.uniform(.30, .43), r.uniform(.24, .40), r.uniform(.88, .922); lean, chest, on = r.uniform(5, 13), r.uniform(.35, .75), r.uniform(.44, .54); toe, heel = r.uniform(-7, 13), r.uniform(28, 50)
    def pose(by=(0, 0, 0, 0, 0), look=(0, 1.35), low=0):   # to his left, forward, down (m), lean and turn (degrees)
        k = dict(hips=[by[0], high-by[2], -by[1]], pelvis=(4+.4*by[3], -turned-by[4]*.5, 0), look=[6*np.sin(np.radians(-look[0])), look[1], -6*np.cos(np.radians(look[0]))], footL=([wide*.5, .095, -deep*(1-on)], (0, -toe)), footR=([-wide*.5, .095, deep*on], (0, -heel)), kneeL=way(8)+[.05, 0, 0], kneeR=way(38)); return body(armed(k, turned*chest+by[4], lean+by[3], low=low))
    return pose
def kneeling(r, kind):
    """On his right knee: 0 sits on his heel, 1 is half way up, 2 kneels tall. The left boot stands flat in front and points where he fires, the right one is on its toes behind the knee."""
    high = [r.uniform(.300, .335), r.uniform(.375, .44), r.uniform(.475, .507)][kind]; turned = [r.uniform(32, 52), r.uniform(24, 44), r.uniform(15, 34)][kind]; lean = [r.uniform(20, 31), r.uniform(13, 23), r.uniform(6, 14)][kind]; chest = r.uniform(.35, .65); deep = [r.uniform(.30, .39), r.uniform(.33, .42), r.uniform(.37, .45)][kind]; out, toe = r.uniform(.05, .19), r.uniform(-8, 12)
    rests, heel = r.uniform(.072, .098), np.radians(r.uniform(70, 82)); thigh = turned+r.uniform(-4, 22); shin = thigh-r.uniform(-6, 16); hip = D([0, high, 0])+qrot(euler(0, -turned, 0), D([-.098, 0, 0])); knee = hip+way(thigh)*np.sqrt(max(0, .43**2-(high-rests)**2)); knee[1] = rests
    ankle = .036+.059*np.cos(heel)+.112*np.sin(heel); back = knee-way(shin)*np.sqrt(.425**2-(ankle-rests)**2); back[1] = ankle
    def pose(by=(0, 0, 0, 0, 0), look=(0, .95), low=0):
        turn = turned+by[4]*.4; side = qrot(euler(0, -turn, 0), D([-.098, 0, 0])); at = D([by[0], 0, -by[1]], float); flat = (at+side-knee)*[1, 0, 1]; at[1] = rests+np.sqrt(max(.43**2-(flat**2).sum(), .02)); h = at+side; mid = (h+back)/2
        k = dict(hips=at, pelvis=(lean*.35, -turn, 0), look=[6*np.sin(np.radians(-look[0])), look[1], -6*np.cos(np.radians(look[0]))], footL=([out, .095, -deep], (0, -toe)), footR=(back, (-np.degrees(heel), -shin-r.uniform(-1, 1)*0)), kneeL=way(turned*.25)+[0, .35, 0], kneeR=knee-mid+[0, 1e-4, 0]); return body(armed(k, turned*chest+by[4], lean+by[3], low=low))
    return pose
def turned_by(a, pose): p, q = pose; t = about(Y, np.radians(a)); return qrot(np.broadcast_to(t, q.shape), p), qmul(np.broadcast_to(t, q.shape), q)
def shifts(r, seconds, much=1., still=.35):
    """When he shifts his weight, and by how much: seldom, and now and then a good deal."""
    t, by = .1, np.zeros(5); out = [(t, by)]
    while t < seconds-.6:
        t += r.uniform(.7, 1.9)
        if r.random() > still: by = r.normal(0, 1, 5)*[.007, .009, .004, 1.1, 1.3]*much*(2 if r.random() < .25 else 1)
        out.append((min(t, seconds-.1), by))
    return out
def hold_aim(r, seconds, kind, watch=False):
    pose = upright(r) if kind < 0 else kneeling(r, kind); keys = []; level = 1.35 if kind < 0 else .95; side = r.choice([-1, 1])
    for n, (t, by) in enumerate(shifts(r, seconds, 1 if kind else 1.3)): a = side*(-1)**n*r.uniform(8, 48) if watch else 0; keys.append((t, pose(by+[0, 0, 0, 0, a*.25], (a, level-r.uniform(0, .25)*watch), watch*.9)))
    return keys, [(0, 0)]
def change(r, a, b, span, seconds, turn=0, rest=.3):
    """From one stance to the other: held, then nothing asked of him until he is there, then he stays in it."""
    end = rest+span; return [(.05, a()), (rest*.55, a()), (rest, a())]+[(end+t-.1, turned_by(turn, b(by))) for t, by in [(.1, np.zeros(5)), (.4, D([.002, .003, 0, .5, .3]))]+shifts(r, seconds-end)[1:]], [(rest, 0), (end, turn)]
SIDES = [90, -90, 50, -50, 120, -120, 70, -70]; ABOUT = [180, -180, 150, -150]
def lying(r, n):
    z = np.load(f'clips2/prone_aim-{n % 3}.npz'); p, q = rig.world(D(z['pose'][[40+17*n % 80]], float)); p, q = p[0], q[0]; return p-p[0]*[1, 0, 1], q
def between_two(r, a, b, span, seconds):
    """Lying is a pose he keeps; standing and kneeling he keeps with small shifts of his weight."""
    rest = .3; held = lambda x: x if callable(x) else (lambda by=0: x); a, b = held(a), held(b); end = rest+span
    return [(.05, a()), (rest*.55, a()), (rest, a())]+[(end+t, b(D([.002, .003, 0, .5, .3])*k)) for t, k in ((0, 0), (.3, 1), (.8, 1.6), (1.4, .6))], [(0, 0)]
def dead(clip, under=None):
    """How a man lies at the end of one of his falls: hips over the origin, head ahead of them. Turned into its mirror image if he lies on the wrong shoulder."""
    p, q = rig.world(D(np.load(f'clips2/{clip}.npz')['pose'][-3:-2], float)); p, q = p[0].copy(), q[0].copy()
    if under and (p[I['ArmL'], 1] < p[I['ArmR'], 1]) != (under == 'L'):
        swap = [I[b[:-1]+('R' if b[-1] == 'L' else 'L')] if b[-1] in 'LR' and b[:-1]+'L' in I and b[:-1]+'R' in I else i for b, i in I.items()]; order = np.arange(len(p)); order[list(I.values())] = swap; p, q = p[order]*[-1, 1, 1], q[order]*[1, -1, -1, 1]
    p = p-p[0]*[1, 0, 1]; h = p[I['Head']]; return turned_by(-np.degrees(np.arctan2(-h[0], -h[2])), (p, q))
def topple(r, start, clip, to, far, span, under=None):
    """Struck where he kneels or stands: holds until the blow, then nothing is asked of him until he lies as a man lies who fell that way."""
    a = start(); p, q = turned_by(to+r.uniform(-14, 14), dead(clip, under)); go = way(to)*far*r.uniform(.85, 1.15); b = (p+go, q); hit = .5
    return [(t, a) for t in (.05, .25, hit)]+[(hit+span*r.uniform(.94, 1.08)+t, b) for t in (0, .25, .6, 1.1, 1.5)], [(0, 0)]
BACKS, FLANKS = ('shot_front-0', 'shot_front-2', 'shot_front-4', 'collapse-3', 'shot_front-1', 'shot_front-3'), ('shot_side-0', 'shot_prone-0', 'shot_prone-1', 'shot_kneel-2')
STANCES = dict(aim=(lambda r, n: hold_aim(r, 6, -1), 6, 6, None, "A person stands in a combat stance and aims a rifle from the shoulder, holding still"),
    kneel_aim=(lambda r, n: hold_aim(r, 6, n % 3), 9, 6, None, "A person kneels on the right knee and aims a rifle from the shoulder, holding still"),
    kneel_watch=(lambda r, n: hold_aim(r, 6, n % 3, True), 6, 6, None, "A person kneels on the right knee holding a rifle, looking around alertly"),
    kneel_down=(lambda r, n: change(r, upright(r), kneeling(r, (n+1) % 3), r.uniform(.62, .85), 5.5), 7, 5.5, None, "A person standing and aiming a rifle quickly drops onto the right knee and keeps aiming the rifle"),
    kneel_up=(lambda r, n: change(r, kneeling(r, n % 3), upright(r), r.uniform(.95, 1.2), 5), 6, 5, None, "A person kneeling on the right knee and aiming a rifle stands up and keeps aiming the rifle"),
    aim_turn=(lambda r, n: (lambda a: change(r, a, a, .30+.45*abs(SIDES[n])/90, 4, SIDES[n]))(upright(r)), 8, 4, None, "A person standing and aiming a rifle turns to the side with quick steps, keeping the rifle at the shoulder"),
    kneel_turn=(lambda r, n: (lambda a: change(r, a, a, .35+.45*abs(SIDES[n])/90, 4.5, SIDES[n]))(kneeling(r, (n+1) % 3)), 8, 4.5, None, "A person kneeling on one knee and aiming a rifle turns to the side, lifting the knee and putting it down again"),
    knee_prone=(lambda r, n: between_two(r, kneeling(r, n % 3), lying(r, n), r.uniform(.62, .80), 3.0), 8, 3.0, None, "A person kneeling on the right knee and aiming a rifle drops forward onto the stomach and keeps aiming the rifle"),
    prone_knee=(lambda r, n: between_two(r, lying(r, n), kneeling(r, n % 3), r.uniform(.88, 1.02), 3.2), 8, 3.2, None, "A person lying on the stomach with a rifle pushes himself up onto the right knee and aims the rifle"),
    stand_prone=(lambda r, n: between_two(r, upright(r), lying(r, n), r.uniform(.80, .95), 3.0), 8, 3.0, None, "A person standing and aiming a rifle throws himself down onto the stomach and aims the rifle lying down"),
    prone_stand=(lambda r, n: between_two(r, lying(r, n), upright(r), r.uniform(1.30, 1.45), 3.4), 8, 3.4, None, "A person lying on the stomach with a rifle gets up quickly and stands aiming the rifle"),
    aim_about=(lambda r, n: (lambda a: change(r, a, a, r.uniform(.85, .98), 3.4, ABOUT[n]))(upright(r)), 4, 3.4, None, "A person standing and aiming a rifle turns to the side with quick steps, keeping the rifle at the shoulder"),
    kneel_about=(lambda r, n: (lambda a: change(r, a, a, r.uniform(1.0, 1.1), 3.4, ABOUT[n]))(kneeling(r, (n+1) % 3)), 4, 3.4, None, "A person kneeling on one knee and aiming a rifle turns to the side, lifting the knee and putting it down again"),
    run_kneel=(lambda r, n: (lambda a: ([(1.9+t, a(by)) for t, by in [(.1, np.zeros(5)), (.4, D([.002, .003, 0, .5, .3]))]+shifts(r, 3.9)[1:]], [(0, 0)]))(kneeling(r, (n+1) % 3)), 6, 5.8, [[0, 3.2], [1.05, 3.2], [1.95, 0], [5.8, 0]], "A person running with a rifle stops and drops onto the right knee, aiming the rifle"),
    kneel_run=(lambda r, n: (lambda a: ([(t, a()) for t in (.05, .2, .35)], [(0, 0)]))(kneeling(r, (n+1) % 3)), 6, 3.0, [[0, 0], [.4, 0], [1.25, 3.2], [3.0, 3.2]], "A person kneeling on one knee with a rifle gets up and runs forward"),
    shot_sink=(lambda r, n: topple(r, kneeling(r, n % 3), BACKS[n % 6], 180 if n % 2 else 150 if n % 4 else -150, .36, .82), 9, 3.3, None, "A person kneeling on the right knee and aiming a rifle is shot in the chest, goes limp and falls over backwards onto his back, lying still"),
    shot_tipr=(lambda r, n: topple(r, kneeling(r, n % 3), FLANKS[n % 4], 80 if n % 2 else 110, .34, .78, 'R'), 6, 3.3, None, "A person kneeling on the right knee and aiming a rifle is shot, goes limp and topples over sideways to the right, lying still"),
    shot_tipl=(lambda r, n: topple(r, kneeling(r, (n+1) % 3), FLANKS[n % 4], -80 if n % 2 else -110, .34, .78, 'L'), 6, 3.3, None, "A person kneeling on the right knee and aiming a rifle is shot, goes limp and topples over sideways to the left, lying still"),
    shot_right=(lambda r, n: topple(r, upright(r), FLANKS[n % 4], 75 if n % 2 else 105, .62, 1.05, 'R'), 5, 3.5, None, "A person standing and aiming a rifle is shot, the legs give way and he falls sideways to the right, lying still"),
    shot_left=(lambda r, n: topple(r, upright(r), FLANKS[n % 4], -75 if n % 2 else -105, .62, 1.05, 'L'), 5, 3.5, None, "A person standing and aiming a rifle is shot, the legs give way and he falls sideways to the left, lying still"))

SOMA = dict(Hips='Hips', Neck='Neck1', Head='Head', Chest='Chest', ClavicleL='LeftShoulder', ArmL='LeftArm', ForearmL='LeftForeArm', HandL='LeftHand', ClavicleR='RightShoulder', ArmR='RightArm', ForearmR='RightForeArm', HandR='RightHand',
    LegL='LeftLeg', ShinL='LeftShin', FootL='LeftFoot', ToeL='LeftToeBase', LegR='RightLeg', ShinR='RightShin', FootR='RightFoot', ToeR='RightToeBase')
def soma(poses):
    """The same poses on the generator's skeleton: local turns of its 77 joints and where its hips are."""
    from convert import q2m, SOURCE
    names, par, rest = SOURCE['names'], SOURCE['parents'], D(SOURCE['rest'], float); M = D([1, 1, -1.]); G = np.zeros((len(poses), len(names), 3, 3)); turned = {n: b for b, n in SOMA.items()}; root = np.zeros((len(poses), 3))
    for f, (p, q) in enumerate(poses):
        away = {b: q2m(qmul(q[I[b]], qinv(rig.tee[b] if b in rig.tee else D([0, 0, 0, 1.]))))*M[:, None]*M for b in SOMA}; mid = q2m(q[I['Spine']])*M[:, None]*M
        for j, n in enumerate(names): G[f, j] = away[turned[n]] if n in turned else mid if n in ('Spine1', 'Spine2') else away['Neck'] if n.startswith('Neck') else G[f, par[j]]
        legs = (rest[names.index('LeftLeg')]+rest[names.index('RightLeg')])/2-rest[0]; root[f] = (p[0]-[0, .028, 0])*M-G[f, 0]@legs
    L = G.copy()
    for j, a in enumerate(par):
        if a >= 0: L[:, j] = np.swapaxes(G[:, a], -1, -2)@G[:, j]
    return L, root

JOBS = dict(dig_stand=(lambda r: dig(r, False), 4, 9.6, "A person digs a hole in the ground with a short shovel, thrusting it in, lifting the soil and throwing it to the left side"),
    dig_knee=(lambda r: dig(r, True), 4, 9.6, "A person kneeling on the right knee digs a hole with a short shovel, thrusting it in, lifting the soil and throwing it to the left side"),
    hammer=(hammer, 6, 8, "A person kneeling on the right knee hammers a stake into the ground with a mallet in the right hand, holding the stake with the left hand"),
    handle=(handle, 6, 8, "A person kneeling on the right knee works with both hands on something in front of him, pulling, twisting and pressing it down"))
def made(name, seed):
    if name in STANCES: keys, face = STANCES[name][0](np.random.default_rng(zlib.crc32(f'{name}{seed}'.encode())), seed); return keys, face
    keys, marks = JOBS[name][0](np.random.default_rng(zlib.crc32(f'{name}{seed}'.encode()))); return [k for k in keys if k[0] < JOBS[name][2]-.05], [m for m in marks if m[1] < JOBS[name][2]-.05]

if __name__ == '__main__':
    os.makedirs(sys.argv[2], exist_ok=True)
    if sys.argv[1] == 'stances':   # fighting stances; the line he fires along is the way he faces
        jobs = []
        for name in sys.argv[3:] or STANCES:
            _, seeds, seconds, path, prompt = STANCES[name]
            for s in range(seeds): keys, face = made(name, s); L, root = soma([k for _, k in keys]); np.savez(f'{sys.argv[2]}/{name}-{s}.npz', frames=D([round(t*FPS) for t, _ in keys]), local=L.astype(np.float32), root=root.astype(np.float32), face=D(face or [], np.float32))
            jobs.append(dict(name=name, prompt=prompt, seconds=seconds, seeds=seeds, path=path and dict(knots=path, turns=[]), face=0, keys=sys.argv[2], **({'at': 'end'} if name == 'run_kneel' else {})))
        json.dump(jobs, open(f'{sys.argv[2]}/jobs.json', 'w'), indent=1)
    elif sys.argv[1] == 'keys':
        jobs = []
        for name, (_, seeds, seconds, prompt) in JOBS.items():
            for s in range(seeds):
                keys, marks = made(name, s); L, root = soma([body(k) for _, k in keys]); np.savez(f'{sys.argv[2]}/{name}-{s}.npz', frames=D([round(t*FPS) for t, _ in keys]), local=L.astype(np.float32), root=root.astype(np.float32), marks=json.dumps(marks))
            jobs.append(dict(name=name, prompt=prompt, seconds=seconds, seeds=seeds, path=None, face=0, keys=sys.argv[2]))
        json.dump(jobs, open(f'{sys.argv[2]}/jobs.json', 'w'), indent=1)
