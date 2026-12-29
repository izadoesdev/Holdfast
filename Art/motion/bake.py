"""Converted takes -> the one file the game reads: bake.py ../../Assets/Resources/Field/Takes.bytes clips/. Every frame knows its ground path, posture, planted boots and which moves it may serve."""
import sys, os, glob
from convert import *
from scipy.ndimage import gaussian_filter1d as smooth, median_filter, maximum_filter1d
I = rig.i; FPS = 30
BONES = ['Hips', 'Spine', 'Chest', 'Neck', 'Head']+[b+s for s in 'LR' for b in ('Clavicle', 'Arm', 'Forearm', 'Hand')]+[b+s for s in 'LR' for b in ('Leg', 'Shin', 'Foot', 'Toe')]
SETS = {n: 1 << k for k, n in enumerate(['go', 'idle', 'aim', 'kneel', 'kneelaim', 'prone', 'proneaim', 'crawl', 'low', 'drag', 'limp', 'glide', 'down', 'treat', 'hurt', 'haul', 'calm', 'ease', 'easekneel', 'sit', 'behind', 'laden'])}
def yaw_of(q): return np.unwrap(2*np.arctan2(q[:, 1], q[:, 3]))
def path_of(p, q, turn=.17):
    """The point on the ground a man moves with, and where he faces: his hips without the sway and bob of each step."""
    h = p[:, I['Hips']]; pad = 30; ext = lambda v: np.concatenate([v[:1]+(v[:1]-v[1:2])*np.arange(pad, 0, -1).reshape((-1,)+(1,)*(v.ndim-1))*1., v, v[-1:]+(v[-1:]-v[-2:-1])*np.arange(1, pad+1).reshape((-1,)+(1,)*(v.ndim-1))*1.])
    xz = smooth(ext(smooth(h[:, [0, 2]], 1.5, axis=0, mode='nearest')), turn*FPS, axis=0)[pad:-pad]; a, b = yaw_of(q[:, I['Hips']]), yaw_of(q[:, I['Chest']]); yaw = (a+b+2*np.pi*np.round((a-b)/(2*np.pi)))/2; yaw = smooth(ext(smooth(yaw, 1.5, mode='nearest')), turn*FPS)[pad:-pad]; return xz, yaw
def facing(z, n, yaw):
    """In a stance set by hand he faces along his rifle, wherever his hips point. Otherwise he faces the way his body does."""
    if 'face' not in z.files or not len(z['face']): return yaw
    t, a = np.arange(n)/FPS, z['face'].astype(float); own = np.degrees(yaw[np.clip((a[:, 0]*FPS).astype(int), 0, n-1)]); a[:, 1] += 360*np.round((own-a[:, 1])/360)   # half way round, his body chose the side
    k = np.clip(np.searchsorted(a[:, 0], t, 'right')-1, 0, max(0, len(a)-2)); u = np.clip((t-a[k, 0])/np.maximum(a[np.minimum(k+1, len(a)-1), 0]-a[k, 0], 1e-6), 0, 1); return np.radians(a[k, 1]+(a[np.minimum(k+1, len(a)-1), 1]-a[k, 1])*u*u*(3-2*u))
def posture(p, q):
    """S upright, C squatting, K on a knee, P face down, B on his back or side."""
    hip, chest = p[:, I['Hips'], 1], p[:, I['Chest'], 1]; knee = np.minimum(p[:, I['ShinL'], 1], p[:, I['ShinR'], 1]); up = qrot(q[:, I['Chest']], D([0, 1., 0]))[:, 1]; front = qrot(q[:, I['Chest']], D([0, 0, -1.]))[:, 1]
    out = np.full(len(p), 'S'); out[hip < .72] = 'C'; out[(knee < .17) & (hip < .75) & (up > .35)] = 'K'; flat = (chest < .5) & (up < .55) & (hip < .42); out[flat] = 'P'; out[flat & (front > -.35)] = 'B'; return ''.join(out)
def settled(post, hip, v):
    """A man squatting low and still is as good as on a knee."""
    low = (hip < .6) & (smooth(v, 3) < .45); return ''.join('K' if c == 'C' and k else c for c, k in zip(post, low))
def rifle(p, q):
    """How the hands carry the rifle around in the chest's frame, away from the take's own average: position and turn, zero while a hand is off it."""
    cq = q[:, I['Chest']]; c = p[:, I['Chest']]; palm = lambda s: p[:, I['Hand'+s]]+qrot(q[:, I['Hand'+s]], D([0, .072, 0])); L, R = (qrot(qinv(cq), palm(s)-c) for s in 'LR')
    gap = np.linalg.norm(L-R, axis=-1); on = ((gap > .16) & (gap < .62)).astype(float); w = np.clip(smooth(on, 4, mode='nearest')*2-1, 0, 1)*on if on.any() else on; a = unit(smooth(L-R, 1.5, axis=0, mode='nearest')); z = -a; x = unit(np.cross(D([0, 1., 0]), z)); y = np.cross(z, x); Q = continuous(m2q(np.stack([x, y, z], -1))); mid = smooth(R*.6+L*.4, 1.5, axis=0, mode='nearest')
    if on.sum() < 10: return np.zeros((len(p), 3)), np.zeros((len(p), 3))
    k = on > 0; m = np.median(mid[k], 0); q0 = unit(Q[k].mean(0)); d = mid-m; r = rotvec(qmul(Q, qinv(q0))); lim = lambda v, a: v*np.minimum(1, a/np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)); return lim(d, .09)*w[:, None], lim(r, .4)*w[:, None]
def pack(q):
    """Three 15-bit components of a quaternion, the largest left out and named by the two spare top bits."""
    q = unit(np.asarray(q, float)); k = np.abs(q).argmax(-1); q = q*np.sign(np.take_along_axis(q, k[..., None], -1)); rest = np.stack([np.delete(np.arange(4), i) for i in range(4)])[k]; v = np.take_along_axis(q, rest, -1)*np.sqrt(2); u = np.clip(np.round((v*.5+.5)*32767), 0, 32767).astype(np.uint16)
    u[..., 0] |= ((k & 1) << 15).astype(np.uint16); u[..., 1] |= ((k >> 1) << 15).astype(np.uint16); return u

def leaning(p, q, yaw):
    """How far the trunk is tipped forward along the way he faces, radians."""
    v = p[:, I['Neck']]-p[:, I['Hips']]; f = np.stack([-np.sin(yaw), 0*yaw, -np.cos(yaw)], -1); return np.arctan2((v*f).sum(-1), v[:, 1])
def straighten(pose, p, q, yaw, v):
    """Generated men stoop. Hold the trunk to what soldiers were filmed doing: 5 degrees walking, 10 running, 15 sprinting, 17 on a knee."""
    post = posture(p, q); lean = leaning(p, q, yaw); most = np.radians(np.interp(v, [0, 1.3, 3, 5], [4, 5.5, 10, 15])); most[D([c == 'K' for c in post]) > 0] = np.radians(17); on = D([c in 'SK' for c in post]); extra = smooth(np.maximum(smooth(lean, 6, mode='nearest')-most, 0)*on, 5, mode='nearest')
    out = pose.copy()
    for b in ('Spine', 'Chest'): out[:, I[b], 3:] = qmul(about([1., 0, 0], extra/2), pose[:, I[b], 3:])
    return out
FIRE = ('rush', 'bent', 'sprint_hold', 'spring_up', 'plunge', 'crouch_walk')
def legs(p, q, hips, ankle, w):
    """Set both boots down at these ankles again after the hips have moved: the knees keep their own hinge."""
    for k, side in enumerate('LR'):
        i, j, f = I['Leg'+side], I['Shin'+side], I['Foot'+side]; hip = hips+qrot(q[:, I['Hips']], rig.offset[i]); on = w > 1e-4
        along = unit(ankle[k]-hip); x = qrot(q[:, i], D([1., 0, 0])); hinge = unit(x-along*(x*along).sum(-1, keepdims=True)); knee, foot = bend(hip, ankle[k], rig.leg, rig.shin, np.cross(hinge, along))
        q[:, i] = np.where(on[:, None], limb(hinge, knee-hip), q[:, i]); q[:, j] = np.where(on[:, None], limb(hinge, foot-knee), q[:, j]); p[:, i], p[:, j], p[:, f] = hip, np.where(on[:, None], knee, p[:, j]), np.where(on[:, None], foot, p[:, f])
def together(q, thigh, shin, foot, flat, name):
    """Lying on his front his legs are a little apart, one more than the other, never spread wide."""
    trunk = qrot(q[:, I['Chest']], D([0, 1., 0])); head = np.arctan2(trunk[:, 0], trunk[:, 2])+np.pi; turned = 0*flat
    for b, most in ((thigh, .3+.2*(sum(map(ord, name)) % 7)/6), (shin, .22)):
        v = qrot(q[:, b], D([0, 1., 0])); own = np.arctan2(v[:, 0], v[:, 2]); level = np.clip(np.hypot(v[:, 0], v[:, 2])/.5-.6, 0, 1); a = (own-head+np.pi) % (2*np.pi)-np.pi; by = (most*np.tanh(a/most)-a)*flat*level*(np.abs(a) < 2.2)
        spin = about([0, 1., 0], by)
        for x in ((thigh, shin, foot) if b == thigh else (shin, foot)): q[:, x] = qmul(spin, q[:, x])
def mend(name, pose, yaw):
    """What generated men do that a loaded man under fire does not: run too upright, kick their heels up to their seat, and lie with their shins in the air."""
    p, q = rig.world(pose); n = len(p); post = posture(p, q); hips = p[:, I['Hips']].copy(); ankle = [p[:, I['Foot'+s]].copy() for s in 'LR']; upright = smooth(D([c in 'SC' for c in post]).astype(float), 5, mode='nearest'); moved = np.zeros(n)
    if name.startswith(FIRE):   # bent double, hips low, whoever it is by his own amount
        side = qrot(about([0, 1., 0], yaw), D([1., 0, 0])); ahead = np.stack([-np.sin(yaw), 0*yaw, -np.cos(yaw)], -1); u = qrot(q[:, I['Chest']], D([0, 1., 0])); lean = smooth(np.arctan2((u*ahead).sum(-1), u[:, 1]), 6, mode='nearest')
        want = .84+.17*(sum(map(ord, name))*37 % 101)/100; w = upright*upright*(3-2*upright); by = np.clip(want-lean, 0, .9)*w
        for b, share in (('Hips', .4), ('Spine', .75), ('Chest', 1.)): q[:, I[b]] = qmul(about(side, -by*share), q[:, I[b]])
        hips += ahead*(-.067*by)[:, None]+np.stack([0*w, -.1*by-.055*w, 0*w], -1); moved = np.maximum(moved, w)
    high = [np.maximum(a[:, 1]-.3, 0)*upright for a in ankle]
    for a, h in zip(ankle, high): a[:, 1] -= .5*h; moved = np.maximum(moved, h*50)
    p[:, I['Hips']] = hips; legs(p, q, hips, ankle, moved)
    flat = np.clip((.68-hips[:, 1])/.38, 0, 1)*np.clip((.8-qrot(q[:, I['Chest']], D([0, 1., 0]))[:, 1])/.3, 0, 1); flat = flat*flat*(3-2*flat)   # low is not lying: on a knee his trunk is up
    for s in 'LR':   # down on his front, his boots are down too
        thigh, i, f = I['Leg'+s], I['Shin'+s], I['Foot'+s]; shin = p[:, f]-p[:, i]; most = .62+(.13-.62)*flat-p[:, i, 1]; above = np.maximum(shin[:, 1]-most, 0)*(flat > 0); on = above > 1e-6
        if not on.any(): continue
        y = np.clip(most+.04*(1-np.exp(-above/.04)), -.98*rig.shin, .98*rig.shin); back = (shin+.2*(p[:, i]-p[:, thigh]))*[1, 0, 1]; to = unit(back)*np.sqrt(rig.shin**2-y*y)[:, None]+np.stack([0*y, y, 0*y], -1); by = np.where(on[:, None], between(unit(shin), unit(to)), D([0, 0, 0, 1.]))
        for b in (i, f): q[:, b] = qmul(by, q[:, b])
        together(q, thigh, i, f, flat, name)
    out = pose.copy(); out[:, I['Hips'], :3] = hips
    for b in ('Hips', 'Spine', 'Chest', 'LegL', 'ShinL', 'FootL', 'LegR', 'ShinR', 'FootR'):
        k = I[b]; a = rig.parents[k]; out[:, k, 3:] = q[:, k] if a < 0 else qmul(qinv(q[:, a]), q[:, k])
    # He hits the ground hard, but his legs weigh something: no joint of them stops dead, and nothing put right here comes on in a moment.
    down = np.clip(smooth((flat > .01).astype(float), 3, mode='nearest')*2, 0, 1)
    for b in ('LegL', 'ShinL', 'FootL', 'LegR', 'ShinR', 'FootR'):
        k = I[b]; was = unit(pose[:, k, 3:]); by = rotvec(qmul(unit(out[:, k, 3:]), qinv(was))); out[:, k, 3:] = qmul(turning(by+(smooth(by, 2.2, axis=0, mode='nearest')-by)*down[:, None]), was)
        Q = continuous(out[:, k, 3:]); out[:, k, 3:] = slerp(unit(Q), unit(smooth(Q, 1.3, axis=0, mode='nearest')), flat)
    return out
def turning(v):
    """The turn a rotation vector stands for."""
    a = np.linalg.norm(v, axis=-1, keepdims=True); return np.concatenate([v*np.where(a > 1e-9, np.sin(a/2)/np.maximum(a, 1e-9), .5), np.cos(a/2)], -1)
LEVEL_TOE = .4847   # how far the toe is bent up from the instep when the boot lies flat
def toed(pose):
    """The generator does not know a boot: toes come out wrung round or folded under. They bend about one axis, as far as leather lets them."""
    out = pose.copy(); t = np.arange(len(pose))
    for s in 'LR':
        q = unit(pose[:, I['Toe'+s], 3:]); q = q*np.where(q[:, 3:] < 0, -1, 1); bend = 2*np.arctan2(q[:, 0], q[:, 3])-LEVEL_TOE; wrung = 2*np.arcsin(np.clip(np.hypot(q[:, 1], q[:, 2]), 0, 1)); fine = (wrung < .35) & (bend > -.35) & (bend < 1.5)
        bend = np.interp(t, t[fine], bend[fine]) if fine.sum() > 4 else 0*bend; bend = smooth(median_filter(bend, 5, mode='nearest'), 1.2, mode='nearest')+LEVEL_TOE; out[:, I['Toe'+s], 3:] = np.stack([np.sin(bend/2), 0*bend, 0*bend, np.cos(bend/2)], -1)
    return out
def steadied(pose):
    """Where he was given a pose the generator puts it in as it is: for that one frame all of him twitches by half a centimetre. While he keeps still it is drawn between its neighbours."""
    pose = pose.copy()
    for _ in range(3):
        p = rig.world(pose)[0]; off = np.zeros(len(p)); off[1:-1] = np.linalg.norm(p[1:-1]-(p[2:]+p[:-2])/2, axis=-1).max(1); slow = smooth(np.linalg.norm(np.gradient(p[:, I['Hips']], axis=0), axis=-1)*FPS, 3) < .3
        for i in np.flatnonzero(slow[1:-1] & (off[1:-1] > .0015) & (off[1:-1] > 1.6*median_filter(off, 9, mode='nearest')[1:-1]) & (off[1:-1] >= off[:-2]) & (off[1:-1] >= off[2:]))+1:
            pose[i, :, :3] = (pose[i-1, :, :3]+pose[i+1, :, :3])/2; b = pose[i+1, :, 3:]; pose[i, :, 3:] = unit(pose[i-1, :, 3:]+b*np.where((pose[i-1, :, 3:]*b).sum(-1, keepdims=True) < 0, -1, 1))
    return pose
def grounded(pose):
    """The generator does not know the ground. A boot that would sink into it is lifted, and a knee that would goes out to its side instead, as a man's does."""
    p, q = rig.world(pose); hips = p[:, I['Hips']].copy(); ankle = [p[:, I['Foot'+s]].copy() for s in 'LR']; wide = lambda v: smooth(maximum_filter1d(v, 5), 1.5, mode='nearest'); changed = False
    sink = [wide(np.maximum(0, np.maximum(.02-p[:, I['Toe'+s], 1], .05-a[:, 1]))) for s, a in zip('LR', ankle)]
    if max(x.max() for x in sink) > .002:
        for a, x in zip(ankle, sink): a[:, 1] += x
        legs(p, q, hips, ankle, (np.maximum(*sink) > 1e-4).astype(float)); changed = True
    for s, side in (('L', 1), ('R', -1)):
        i, j, f = I['Leg'+s], I['Shin'+s], I['Foot'+s]
        if p[:, j, 1].min() > .035: continue
        n = unit(p[:, f]-p[:, i]); mid = p[:, i]+n*((p[:, j]-p[:, i])*n).sum(-1, keepdims=True); u = p[:, j]-mid; v = np.cross(n, u); way = np.where((v*qrot(q[:, I['Hips']], D([side, 0, 0]))).sum(-1) > 0, 1., -1.); by = np.radians(np.arange(0, 112, 2)); high = mid[:, 1:2]+u[:, 1:2]*np.cos(by)+way[:, None]*v[:, 1:2]*np.sin(by)
        a = wide(np.where((high > .04).any(1), by[(high > .04).argmax(1)], by[high.argmax(1)])*np.clip(np.linalg.norm(u, axis=-1)/.05, 0, 1))*way; turned = about(n, a); K = mid+u*np.cos(a)[:, None]+v*np.sin(a)[:, None]; p[:, j] = K; changed = True
        for b in (i, j): q[:, b] = qmul(turned, q[:, b])
    if not changed: return pose
    out = pose.copy()
    for s in 'LR':
        for b in ('Leg'+s, 'Shin'+s, 'Foot'+s): i = I[b]; out[:, i, 3:] = qmul(qinv(q[:, rig.parents[i]]), q[:, i])
    return out
BOOT_LEVEL = D([[1., 0, 0], [0, -.466, .885], [0, -.885, -.466]])   # the axes of the foot bone when the boot lies flat, in columns
def resting(pose, held, name):
    """While he lies still on his front nothing holds his boots up on their toes: each lies on its inner edge, toes turned out, more than shoulders' width from the other, and his knee falls outwards. Before he moves he digs his toes in again. A boot on its edge does not stand on its sole."""
    if name.startswith(('shot', 'collapse', 'crawl', 'drag', 'treat', 'limp')): return pose, held, np.zeros(len(pose), bool)
    p, q = rig.world(pose); n = len(p); pace = lambda b: smooth(np.linalg.norm(np.gradient(p[:, I[b]], axis=0), axis=-1)*FPS, 2, mode='nearest'); still = D([c == 'P' for c in posture(p, q)]) & (p[:, I['Hips'], 1] < .32) & (pace('Hips') < .16) & (np.maximum(pace('FootL'), pace('FootR')) < .5); spine = unit((p[:, I['Hips']]-p[:, I['Neck']])*[1, 0, 1]); w = np.zeros(n)
    for s in 'LR': still &= (unit((p[:, I['Foot'+s]]-p[:, I['Leg'+s]])*[1, 0, 1])*spine).sum(-1) > .75   # stretched out behind him, not drawn up
    for a, b in spans(still, 14):
        i = np.arange(a, b); w[a:b] = np.minimum(1 if a == 0 else (i-a)/10, 1 if b == n else (b-1-i)/10).clip(0, 1)
    w = w*w*(3-2*w)
    if w.max() < .5: return pose, held, w > 1
    own = lambda k: (sum(map(ord, name))*k % 101)/100; up = D([0, 1., 0]); across = lambda v, d: unit(v-d*(v*d).sum(-1, keepdims=True)); left = np.cross(up, spine); out = pose.copy()
    ankle = [smooth(p[:, I['Foot'+s]], 5, axis=0, mode='nearest') for s in 'LR']; more = np.maximum(.56+.12*own(29)-((ankle[0]-ankle[1])*left).sum(-1), 0)[:, None]/2
    for k, (s, side) in enumerate((('L', 1.), ('R', -1.))):
        i, j, f, t = (I[b+s] for b in ('Leg', 'Shin', 'Foot', 'Toe')); H, A = p[:, i], ankle[k]+left*side*more; high = .054+.004*own(41+k); far = np.clip(np.linalg.norm(A-H, axis=-1), .62, .838); way = unit((A-H)*[1, 0, 1])
        A = H*[1, 0, 1]+way*np.sqrt(np.maximum(far**2-(H[:, 1]-high)**2, .01))[:, None]+up*high; along = unit(A-H); near = (rig.leg**2-rig.shin**2+far**2)/(2*far); bow = np.sqrt(rig.leg**2-near**2); sinks = np.clip((H[:, 1]+along[:, 1]*near-.052)/bow, -1, np.cos(np.radians(48)))   # the knee goes down as far as there is room
        pole = across(-up, along)*sinks[:, None]+across(left*side, along)*np.sqrt(1-sinks**2)[:, None]; hinge = np.cross(along, pole); K, F = bend(H, A, rig.leg, rig.shin, pole); splay = np.radians(52+16*own(61+k)); toes = way*np.cos(splay)+across(left*side, way)*np.sin(splay)
        x = np.broadcast_to(up*side, toes.shape); turns = {i: limb(hinge, K-H), j: limb(hinge, F-K), f: m2q(np.stack([x, np.cross(-toes, x), -toes], -1)@BOOT_LEVEL)}; above = q[:, rig.parents[i]]
        for b in (i, j, f): out[:, b, 3:] = slerp(unit(pose[:, b, 3:]), unit(qmul(qinv(above), turns[b])), w); above = turns[b]
        out[:, t, 3:] = slerp(unit(pose[:, t, 3:]), np.tile([np.sin(LEVEL_TOE/2), 0, 0, np.cos(LEVEL_TOE/2)], (n, 1)), w)
    return out, held & (w < .02)[:, None], w > .95
def busy(name, p, q):
    """Hands that do something of their own while he is at rest. Otherwise they hang at his sides, which in the game means they hold the rifle."""
    out = np.zeros((len(p), 2), bool)
    if not name.startswith(('rest_', 'radio')): return out
    for k, s in enumerate('LR'):
        v = qrot(qinv(q[:, I['Chest']]), p[:, I['Hand'+s]]+qrot(q[:, I['Hand'+s]], D([0, .072, 0]))-p[:, I['Chest']]); out[:, k] = smooth(((v[:, 1] > -.33) | (v[:, 2] < -.42)).astype(float), 4, mode='nearest') > .5
    out[p[:, I['Hips'], 1] < .3, 1] &= name.startswith('rest_boot'); out[:, 1] &= not name.startswith(('rest_standup', 'rest_sitdown')); return out   # seated or getting up, his right hand stays on the grip
def settle(pose, held, yaw):
    """On a knee each boot rests on one spot. The generator lets them creep and does not mark the one on its toes."""
    p, q = rig.world(pose); n = len(p); still = smooth(np.linalg.norm(np.gradient(p[:, I['Hips']], axis=0), axis=-1)*FPS, 3) < .3; knee = D([c in 'CK' for c in posture(p, q)]) & still & (p[:, I['Hips'], 1] < .66); held = held.copy(); ankle = []
    for k, s in enumerate('LR'):
        f = I['Foot'+s]; a, F = p[:, f].copy(), q[:, f].copy(); at, turn = np.zeros_like(a), np.zeros((n, 4)); w = np.zeros(n)
        for x, y in spans(knee, 10):
            cut = [x]; here = a[x]
            for t in range(x+1, y):
                if np.linalg.norm(a[t]-here) > .06: cut.append(t); here = a[t]
            for u, v in zip(cut, cut[1:]+[y]):
                if v-u < 10: continue
                m = np.median(a[u:v], 0); at[u:v] = m; Q = continuous(F[u:v]); turn[u:v] = unit(np.median(Q, 0)); w[u:v] = np.minimum(1, np.minimum(np.arange(1, v-u+1), np.arange(v-u, 0, -1))/6.); held[u+2:v-2, 2*k+1] = True
        ball = p[:, I['Toe'+s]]; rests = (p[:, I['Hips'], 1] < .7) & (ball[:, 1] < .075) & (smooth(np.linalg.norm(np.gradient(ball[:, [0, 2]], axis=0), axis=-1)*FPS, 1) < .18) & (qrot(q[:, I['Chest']], D([0, 1., 0]))[:, 1] > .3)
        for x, y in spans(rests, 5): held[max(0, x-2):y+1, 2*k+1] = True   # low and still, the ball of his foot bears him
        w = w*w*(3-2*w); on = w > 0; a[on] += (at[on]-a[on])*w[on, None]; F[on] = slerp(F[on], turn[on], w[on]); q[:, f] = F; ankle.append(a)
    keep = [q[:, I['Foot'+s]].copy() for s in 'LR']; legs(p, q, p[:, I['Hips']].copy(), ankle, D([np.any([np.abs(ankle[k]-rig.world(pose)[0][:, I['Foot'+s]]).max(-1) > 1e-5 for k, s in enumerate('LR')], 0)])[0].astype(float)); out = pose.copy()
    for k, s in enumerate('LR'):
        for b in ('Leg'+s, 'Shin'+s, 'Foot'+s): i = I[b]; out[:, i, 3:] = qmul(qinv(q[:, rig.parents[i]]), q[:, i])
    return out, held
def narrow(pose, v):
    """Nobody stands, kneels or walks with his boots further apart than a man's step: the step that took one of them there is shortened."""
    p, q = rig.world(pose); n = len(p); ankle = [p[:, I['Foot'+s]].copy() for s in 'LR']; upright = qrot(q[:, I['Chest']], D([0, 1., 0]))[:, 1] > .3; most = np.interp(smooth(v, 3), [.4, 1.6], [.8, .88]); slow = upright & (smooth(v, 3) < 1.8); moved = np.zeros(n)
    for _ in range(6):
        d = (ankle[1]-ankle[0])*[1, 0, 1]; far = np.linalg.norm(d, axis=-1); over = np.where(slow, far-most, 0)
        if over.max() < .02: break
        t = int(over.argmax()); rests = [smooth(np.linalg.norm(np.gradient(a[:, [0, 2]], axis=0), axis=-1)*FPS, 1) < .35 for a in ankle]
        def stay(k):   # while this boot stays where it is now, and the swings before and after that
            a = b = t
            while a > 0 and rests[k][a-1]: a -= 1
            while b < n-1 and rests[k][b+1]: b += 1
            x, y = a, b
            while x > 0 and not rests[k][x-1]: x -= 1
            while y < n-1 and not rests[k][y+1]: y += 1
            return x, a, b, y
        k = max((0, 1), key=lambda k: stay(k)[1] if rests[k][t] else n+k); x, a, b, y = stay(k) if rests[k][t] else (max(0, t-9), t, t, min(n-1, t+9)); i = np.arange(n)
        w = np.where(i < a, ease(i, x-(x == a), a) if x < a else 0*i+(a == 0), np.where(i > b, 1-ease(i, b, y+(y == b)) if y > b else 0*i+(b == n-1), 1.)); by = unit(d[t])*over[t]*(-1 if k else 1)
        ankle[k] += by*w[:, None]; moved = np.maximum(moved, w)
    if not moved.any(): return pose
    legs(p, q, p[:, I['Hips']].copy(), ankle, moved); out = pose.copy()
    for s in 'LR':
        for b in ('Leg'+s, 'Shin'+s, 'Foot'+s): i = I[b]; out[:, i, 3:] = qmul(qinv(q[:, rig.parents[i]]), q[:, i])
    return out
PAD = .08   # his knee joint, with the pad under it, when he kneels on it
def rested(pose, name):
    """The knee he kneels on lies on the ground. Its boot stays where it is, so the knee goes on the shin's circle round that boot, and his hips follow it by the length of the thigh. The nearer the ground the knee is, the more so."""
    p, q = rig.world(pose); h = p[:, I['Hips'], 1]; low = lambda a, b, x: np.clip((x-a)/(b-a), 0, 1); w = low(.2, .25, h)*low(.68, .6, h)*low(.2, .4, qrot(q[:, I['Chest']], D([0, 1., 0]))[:, 1])
    if (w > .5).sum() < 8: return pose
    rear = 'R' if ((p[:, I['ShinR'], 1]-p[:, I['ShinL'], 1])*w).sum() < 0 else 'L'; thigh, knee, foot = I['Leg'+rear], I['Shin'+rear], I['Foot'+rear]; w = smooth(w*low(.3, .2, p[:, knee, 1]), 2.5, mode='nearest'); on = w > 1e-3
    if not on.any(): return pose
    ankle = [p[:, I['Foot'+s]].copy() for s in 'LR']; own = p[:, I['Hips']].copy(); by = 0*own; P, Q = p.copy(), q.copy(); rise = PAD+.012*((sum(map(ord, name))*53 % 101)/50-1)-p[:, foot, 1]
    def seated(shift):
        P, Q = p.copy(), q.copy(); P[:, I['Hips']] = own+shift; legs(P, Q, own+shift, ankle, on.astype(float)); return P, Q
    for _ in range(4):
        A, K, H = P[:, foot], P[:, knee], P[:, thigh]; to = A+unit((K-A)*[1, 0, 1])*np.sqrt(np.maximum(rig.shin**2-rise**2, 0))[:, None]+np.stack([0*rise, rise, 0*rise], -1); by = by+(to+unit(H-to)*rig.leg-H)*on[:, None]; P, Q = seated(by)
    by = smooth(by*w[:, None], 1.5, axis=0, mode='nearest'); P, Q = seated(by); out = pose.copy(); out[:, I['Hips'], :3] = own+by
    for s in 'LR':
        for b in ('Leg'+s, 'Shin'+s, 'Foot'+s): i = I[b]; out[:, i, 3:] = qmul(qinv(Q[:, rig.parents[i]]), Q[:, i])
    return out
def crossing(name, z):
    """A way over a wall or up a flight of stairs, a man dragged along or a turn on the ground, every frame of it set by hand with the way under it and, on stairs, how high that way is. Whichever palm bears him is written where other takes say which hand is busy."""
    pose, w = z['pose'].astype(float), z['way']; m = len(pose)//2*2; pose, w = pose[:m], w[:m]; p, q = rig.world(pose); yaw = w[:, 2]; back = about([0, 1., 0], -yaw); local = pose[:, [I[b] for b in BONES], 3:].copy(); local[:, 0] = qmul(back, local[:, 0])
    return dict(name=name, n=m, p=p, q=q, root=w[:, :2], yaw=yaw, local=local, hips=qrot(back, p[:, 0]-np.stack([w[:, 0], w[:, 3] if w.shape[1] > 3 else 0*yaw, w[:, 1]], -1)), held=z['held'][:m] > 0, busy=z['palms'][:m] > 0, gun=np.zeros((m, 6)), post=('P' if p[:, I['Hips'], 1].max() < .36 else 'S')*m, speed=np.linalg.norm(np.gradient(w[:, :2], axis=0), axis=-1)*FPS, **{k: z[k] for k in ('over',) if k in z.files})
def working(name, z):
    """A man at work, every frame of it set by hand. He stays where he stands. In place of the way his rifle goes in his hands it says where his tool is."""
    pose = z['pose'].astype(float); n = len(pose)//2*2; pose = pose[:n]; p, q = rig.world(pose); high = p[:, I['Hips'], 1].max()
    return dict(name=name, n=n, p=p, q=q, root=np.zeros((n, 2)), yaw=np.zeros(n), local=pose[:, [I[b] for b in BONES], 3:].copy(), hips=p[:, 0].copy(), held=z['held'][:n] > 0, busy=z['palms'][:n] > 0, kit=z['kit'][:n], gun=z['tool'][:n], post=('P' if high < .28 else 'K' if high < .6 and not name.startswith('ride') else 'S')*n, speed=np.zeros(n), work=z['work'], left=bool(z['left']), **({'over': [int(x) for x in z['over']]} if 'over' in z.files else {}))
def load(f):
    """A converted take with everything the runtime wants per frame. Past the last pose set by hand a man who ran up and knelt would get up again."""
    z = np.load(f)
    if 'way' in z.files: return crossing(os.path.basename(f)[:-4], z)
    if 'work' in z.files: return working(os.path.basename(f)[:-4], z)
    pose = steadied(toed(z['pose'].astype(float))); pose = pose[:158] if 'run_kneel' in f and 'face' in z.files else pose; p, q = rig.world(pose); root, yaw = path_of(p, q); yaw = facing(z, len(p), yaw); by_hand = 'face' in z.files and len(z['face'])
    if not by_hand and not os.path.basename(f).startswith(('rush', 'crouch', 'flinch', 'drag', 'treat', 'kneel_grab', 'shot', 'collapse', 'dive', 'limp', 'throw', 'vault', 'step_wall', 'bent', 'plunge', 'spring', 'tuck', 'popup', 'wall', 'wave', 'point_low')): pose = straighten(pose, p, q, yaw, smooth(np.linalg.norm(np.gradient(root, axis=0), axis=-1)*FPS, 6))
    pose = mend(os.path.basename(f), pose, yaw); pose, kept = settle(pose, z['held'][:len(pose)], yaw); pose = rested(pose if by_hand else narrow(pose, np.linalg.norm(np.gradient(root, axis=0), axis=-1)*FPS), os.path.basename(f)); pose, kept, lies = resting(grounded(pose), kept, os.path.basename(f)); pose, kept = pose[:len(pose)//2*2], kept[:len(kept)//2*2]; p, q = rig.world(pose); root, yaw = path_of(p, q); yaw = facing(z, len(p), yaw)
    n = len(p); back = about([0, 1., 0], -yaw); at = np.stack([root[:, 0], 0*yaw, root[:, 1]], -1)
    local = pose[:, [I[b] for b in BONES], 3:].copy(); local[:, 0] = qmul(back, local[:, 0]); hips = qrot(back, p[:, 0]-at); gp, gr = rifle(p, q)
    post = settled(posture(p, q), hips[:, 1], np.linalg.norm(np.gradient(root, axis=0), axis=-1)*FPS)
    if os.path.basename(f).startswith('rest_'): post = post.replace('P', 'K')   # bent low over his boot, never on his stomach
    return dict(name=os.path.basename(f)[:-4], n=n, p=p, q=q, root=root, yaw=yaw, local=local, hips=hips, held=kept, lies=lies[:n], busy=busy(os.path.basename(f), p, q), gun=np.concatenate([gp, gr], -1), post=post, speed=np.linalg.norm(np.gradient(root, axis=0), axis=-1)*FPS)

LEVEL = dict(S=0, C=1, K=2, P=3, B=4)
def level(post): return D([{'S': 0, 'C': 0, 'K': 1, 'P': 2, 'B': 3}[c] for c in post])
def change(c, a, b, full=False):
    """The frames in which a take goes from one posture to another: when it starts to move and when it has settled. None if he does not come to rest in it."""
    lv = level(c['post']); hold = lambda v, n: [i for i in range(len(lv)-n) if (lv[i:i+n] == v).all()]; done = next((i for i in hold(b, 8) if (lv[:i] == a).any()), None)
    if done is None: return None
    begin = max(i for i in range(done) if lv[i] == a); h = c['hips'][:, 1]; v = np.linalg.norm(np.gradient(c['p'][:, [I['Hips'], I['Chest']]], axis=0), axis=-1).max(1)*FPS; quiet = smooth(v, 2)
    while begin > 1 and quiet[begin] > (.35 if c['speed'][:begin].max() < .6 else .9) and h[begin] < h[:begin].max()-.02: begin -= 1
    while full and begin > 1 and quiet[begin] > .2 and h[begin] > h[:begin].min()+.02: begin -= 1   # all of a push-up, from his stomach
    while done < len(lv)-6 and quiet[done] > .3: done += 1
    return (begin, done) if lv[done] == b else None
class Book:
    def __init__(s): s.clips, s.acts = [], []
    def add(s, c, uses, acts=()):
        c['use'] = np.zeros(c['n'], np.uint32)
        for name, mask in uses.items(): c['use'][mask] |= SETS[name]
        k = len(s.clips); s.clips.append(c)
        for name, a, enter, mark, to in acts: s.acts.append((name, k, int(max(a, 0)), int(max(enter, 0)), int(mark), int(min(to, c['n']-3)), c['n'], int(c.get('left', False))))
    def write(s, path):
        out = [0x5354, len(s.clips)]; text = lambda t: [len(t)]+[ord(x) for x in t]
        for c in s.clips: out += text(c['name'])+[c['n']]
        out += [len(s.acts)]
        for a in s.acts: out += text(a[0])+list(a[1:])
        small = lambda v: np.clip(np.round(v/1e-4), -32767, 32767).astype(np.int16).view(np.uint16); f32 = lambda v: np.ascontiguousarray(np.asarray(v, np.float32)).view(np.uint16).reshape(len(v), -1); rows = []
        for c in s.clips:
            n = c['n']; r = np.zeros((n, 81), np.uint16); r[:, :63] = pack(c['local']).reshape(n, 63); r[:, 63:66] = small(c['hips']); r[:, 66:72] = f32(np.stack([c['root'][:, 0], c['root'][:, 1], c['yaw']], -1))
            r[:, 72:78] = small(c['gun']); h = c['held'].astype(int); b = c['busy'].astype(int); r[:, 78] = h@[1, 2, 4, 8]+b@[16, 32, 64, 128][:b.shape[1]]+(D([LEVEL[x] for x in c['post']]).astype(int) << 8)+(c['kit'].astype(int) << 11 if 'kit' in c else 0); r[:, 79] = c['use'] & 65535; r[:, 80] = c['use'] >> 16; rows.append(r)
        raw = np.concatenate([np.asarray(out, np.uint16)]+[r.reshape(-1) for r in rows]); raw.astype('<u2').tofile(path); return sum(c['n'] for c in s.clips), raw.nbytes

# What each of these takes is and which part of it: the act's name, its first frame and its last.
REST = dict(rest_drink=('drink', 0, None), rest_drink_kneel=('drink', 0, None), rest_mag=('mag', 8, None), rest_wipe=('wipe', 4, 160), rest_radio=('radio', 0, None), rest_map=('map', 6, None), rest_point=('show', 6, None), rest_boot=('boot', 0, None), rest_sling=('sling', 20, 170), rest_start=('start', 40, None))
# Seen and turned down: they stoop, fumble or do not do what they were asked for.
POOR = {f'{n}-{k}' for n, ks in (('rest_shift', '023'), ('rest_sling', '0123'), ('rest_map', '0123'), ('prone_turn', '01234567'), ('shot_side', '2'), ('shot_sprint', '4')) for k in ks}

def stride(c):
    """Steps a second and how hard his hips are thrown about while he runs in this take. Generated sprints often patter or judder."""
    v = smooth(c['speed'], 3); run = v > 2.6; h = c['held']; gaps = []
    for x in (h[:, :2].any(1), h[:, 2:].any(1)):
        on = np.flatnonzero(np.diff(x.astype(int)) > 0)+1; gaps += [(b-a)/FPS for a, b in zip(on, on[1:]) if run[a:b].all() and b-a < FPS]
    p = c['p'][:, I['Hips']]; jolt = np.linalg.norm(p[2:]-2*p[1:-1]+p[:-2], axis=-1)*FPS**2; k = run[1:-1].copy(); k[:3] = k[-3:] = False
    return (2/np.median(gaps) if len(gaps) > 1 else 0, np.percentile(jolt[k], 95) if k.sum() > 9 else 0, np.median(v[run]) if run.any() else 0)
TURNS = dict(aim_turn=('aim', 'turn'), aim_about=('aim', 'turn'), kneel_turn=('kneel', 'kneel-turn'), kneel_about=('kneel', 'kneel-turn'), prone_turn=('prone', 'prone-turn'))
def legs_at(c):
    """How his legs stand, seen from his hips the way he faces. Left, then right: how far the boot is ahead and which way it points (degrees to his right), how far out to that side it is, how high the knee is and how far ahead of the boot."""
    p, q = c['p'], c['q']; ahead, right = D([-np.sin(c['yaw']), 0*c['yaw'], -np.cos(c['yaw'])]).T, D([-np.cos(c['yaw']), 0*c['yaw'], np.sin(c['yaw'])]).T; out = []
    for s, side in (('L', -1), ('R', 1)):
        boot, knee = p[:, I['Foot'+s]], p[:, I['Shin'+s]]; toes = qrot(q[:, I['Foot'+s]], D([0, .885, .466])); d = boot-p[:, I['Hips']]; out.append(dict(ahead=(d*ahead).sum(-1), out=side*(d*right).sum(-1), turn=np.degrees(np.arctan2((toes*right).sum(-1), (toes*ahead).sum(-1))), knee=knee[:, 1], over=((knee-boot)*ahead).sum(-1)))
    return out
DRESSES = {'mend-0': ('mend', 'bind'), 'mend-2': ('bind',), 'mend-3': ('mend', 'bind'), 'mend-4': ('mend', 'bind')}   # a tourniquet is for an arm or a leg, packing for where none can go round
def rules(c):
    """What a take may be used for, by its name and by what the body in it is really doing."""
    if 'over' in c: return {}, [(c['name'].rsplit('-', 1)[0].replace('_', '-'), *c['over'])]
    if 'work' in c: a, b = c['work']; return {}, [(kind, a, a, a, b) for kind in DRESSES.get(c['name'], (c['name'].rsplit('-', 1)[0].replace('_left', '').replace('_', '-'),))]   # always from its beginning
    n, name, lv, v = c['n'], c['name'], level(c['post']), c['speed']; S, K, P, B = lv == 0, lv == 1, lv == 2, lv == 3; stem = name.rsplit('-', 1)[0]; tall = c['hips'][:, 1] > .8; acts = []; uses = {}; t = np.arange(n); still = (smooth(v, 3) < .22) & (np.abs(smooth(np.gradient(c['yaw']), 2))*FPS < .3)
    def act(label, a, b, before=9, after=2, full=False):
        r = change(c, a, b, full)
        if r: acts.append((label, r[0]-before, r[0]+after, (r[0]+r[1])//2, r[1]))
        return r
    # A man who may have to fire kneels with his left boot in front, pointing where he fires, his right knee down and that boot behind it. Standing, neither boot points away from there.
    near, far = legs_at(c); knelt = K & (near['ahead'] > .12) & (np.abs(near['turn']) < 35) & (near['knee'] > .3) & (far['knee'] < .16) & (far['over'] > .1); square = S & (np.abs(near['turn']) < 45) & (np.abs(far['turn']) < 60)
    if stem.startswith(('walk_', 'run_', 'sprint', 'side_')) and stem != 'run_kneel' or stem == 'signal_walk': uses['go'] = S & tall
    if stem.startswith('idle') or stem in ('turn_l', 'turn_r', 'turn_about'): uses['idle'] = S & still
    if stem.startswith(('walk_a', 'walk_b', 'run_a', 'run_b', 'run_stop', 'sprint_stop')): uses['idle'] = S & (smooth(v, 3) < .06) & (c['held'].sum(1) >= 4)
    if stem in ('aim', 'kneel_up', 'prone_stand'): uses['aim'] = S & still
    if stem in TURNS:   # from the moment he begins to come round until he has
        k, label = TURNS[stem]; y = np.abs(c['yaw']-c['yaw'][0]); a, b = (int(np.argmax(y > w*y[-1])) for w in (.04, .96)); acts.append((label, a-5, a+3, (a+b)//2, b+3)); uses.update({u: {'aim': S, 'kneel': K, 'prone': P}[k] & still for u in ((k,) if k == 'aim' else (k, k+'aim'))})
    if stem in ('glide', 'side_l', 'side_r', 'walk_back'): uses['glide'] = S
    run = S & (c['hips'][:, 1] > .66)   # running bent he is still on his legs; lower than that he is on his way down or up
    if stem == 'crouch_walk': uses['low'] = S & (v > .25)
    if stem == 'rush': uses['low'] = run & (v > 2.2)
    if stem == 'limp': uses['limp'] = S
    if stem == 'laden': uses['laden'] = S & (c['hips'][:, 1] > .7)
    if stem in ('bent_run', 'bent_fast', 'bent_long', 'bent_load', 'bent_pace', 'bent_gain', 'bent_race'): uses['low'] = run & (v > 1.5)
    if stem == 'sprint_hold': uses['low'] = run & (v > 3.9)
    if stem == 'bent_start':   # from a crouch to a sprint in half a second
        go = next(i for i in range(4, n) if v[i] > .12); top = next(i for i in range(go, n) if v[i] > 3.7); uses['low'] = run & (v > 2.4)
        acts.append(('kneel-rush', go-2, go+6, (go+top)//2, top))
    if stem in ('bent_stop', 'bent_halt'): act('kneel', 0, 1, 30); uses['low'] = run & (v > 1.5)
    if stem == 'spring_up': act('prone-rush', 2, 0); uses['low'] = run & (v > 2.5)
    if stem == 'plunge':
        r = change(c, 0, 2)
        if r:   # from the moment his hips start down: he has already thrown himself
            flat = next(i for i in range(n) if c['p'][i, I['Chest'], 1] < .3); go = max([i for i in range(flat) if c['hips'][i, 1] > .75] or [r[0]]); acts.append(('prone', go-3, go+3, flat, r[1])); uses['low'] = S & (v > 2) & (t < go-6)
        if r: uses['proneaim'] = uses['prone'] = P & (t > r[1]) & still
    if stem in ('kneel_watch', 'kneel_aim'): uses['kneel'] = uses['kneelaim'] = K & still
    if stem in ('kneel_down', 'run_kneel'):
        r = act('kneel', 0, 1, 30 if stem == 'run_kneel' else 9)
        if r: uses['kneelaim'] = uses['kneel'] = K & (t > r[1])
    if stem == 'kneel_up': act('rise', 1, 0, 4, full=True)
    if stem in EASY:
        go = smooth(np.abs(np.gradient(c['hips'][:, 1]))*FPS, 2) > .06; a, b = np.flatnonzero(go)[[0, -1]]; hand = np.flatnonzero(c['busy'][:, 0]); a = min(a, hand[0]) if len(hand) else a; acts.append(('kneel-easy' if stem == 'easy_down' else 'rise-easy', a-6, a+2, (a+b)//2, b+6))
    if stem == 'prone_stand': act('prone-rise', 2, 0, 4, full=True)
    if stem == 'kneel_walk': act('kneel-walk', 1, 0); uses['go'] = S & tall
    if stem in ('kneel_run', 'rush'): act('kneel-run' if stem == 'kneel_run' else 'kneel-rush', 1, 0)   # under fire he bursts out of it bent double
    if stem == 'kneel_run': uses['go'] = S & tall & (v > 1)
    if stem in ('dive', 'stand_prone', 'kneel_lie'):
        r = act('prone', 0, 2, 6)
        if r: x = acts.pop(); acts.append((*x[:3], next((i for i in range(max(0, x[1]), n) if c['p'][i, I['Chest'], 1] < .3), x[3]), x[4]))
        if r: uses['proneaim'] = uses['prone'] = P & (t > r[1]) & still
    if stem == 'prone_drop':   # all four begin with the boots 66 to 80 cm apart, as nobody stands: only the lying men are of use
        r = change(c, 0, 2)
        if r: uses['proneaim'] = uses['prone'] = P & (t > r[1]) & still
    if stem == 'knee_prone': act('kneel-prone', 1, 2)
    if stem in ('prone_aim', 'prone_look', 'kneel_prone', 'knee_prone', 'reload_prone'): uses['proneaim'] = uses['prone'] = P & still
    if stem == 'crawl': uses['crawl'] = P & (v > .2)
    if stem == 'prone_run': act('prone-run', 2, 0); uses['go'] = S & tall & (v > 2)
    if stem == 'prone_knee':
        r = act('prone-kneel', 2, 1, 4, full=True)
        if r: uses['kneelaim'] = uses['kneel'] = K & (t > r[1]) & still
    if stem.startswith('throw'):   # over his head with the right hand: marked where the hand is fastest forwards
        back = about([0, 1., 0], -c['yaw']); w = qrot(back, c['p'][:, I['HandR']]-c['p'][:, I['Hips']]); fast = np.where(c['p'][:, I['HandR'], 1] > 1.1, -np.gradient(w[:, 2])*FPS, -9); k = int(fast[8:-20].argmax())+8
        if fast[k] > 2.5: acts.append(('throw', k-20, k-12, k, k+16))
    if stem == 'tow': go = next(i for i in range(n) if v[i] > .1); acts.append(('lift', 0, 3, 20, go)); uses['drag'] = S & (t >= go-2)   # until he sets off he is lifting
    if stem == 'unload': acts.append(('unload', 0, 3, 20, 75)); uses['drag'] = S & (t >= 75)   # both fists have him at 20, and at 75 he is out of the cab (Person.PullTicks)
    if 'rest' in c and c['rest'] < n:
        hit, down = blow(c)
        if hit+10 < down < hit+44: acts.append(('fall', max(0, hit-3), hit+3, down, c['rest'])); uses['down'] = t >= c['rest']
    if stem == 'roll_back': acts.append(('roll', 0, 20, n//2, n-8)); uses['down'] = (t > n-30) & B
    # Nobody is after them: an easy upright gait, standing about, a knee, a seat, and the things men do with their hands meanwhile.
    d = c['p'][:, I['Neck']]-c['p'][:, I['Hips']]; lean = np.degrees(np.arctan2(-d[:, 0]*np.sin(c['yaw'])-d[:, 2]*np.cos(c['yaw']), d[:, 1])); easy = smooth(lean, 5)
    if stem in ('jog_a', 'jog_b', 'jog_walk', 'jog_start', 'jog_stop', 'stroll', 'walk_a', 'walk_b', 'walk_slow', 'walk_fast', 'walk_run', 'run_slow', 'run_walk') or stem.startswith(('walk_t', 'run_t')): uses['calm'] = S & tall & (easy < 19)
    if stem in ('jog_a', 'jog_b', 'jog_start', 'jog_stop', 'jog_walk', 'stroll'): uses['go'] = S & tall
    if stem in ('idle_guard', 'rest_shift', 'rest_mag', 'rest_wipe', 'rest_radio', 'radio'): uses['ease'] = S & still & (easy < 13)
    if stem in ('kneel_watch', 'kneel_down', 'rest_watch', 'rest_point', 'rest_knees', 'rest_drink_kneel', 'easy_down'): uses['easekneel'] = K & still & (easy < 34)
    for k in ('ease', 'easekneel'):
        if k in uses: uses[k] = uses[k] & ~c['busy'].any(1)
    if stem in ('rest_sit', 'rest_sitdown'): uses['sit'] = (c['hips'][:, 1] < .3) & (smooth(v, 3) < .1) & (t > (0 if stem == 'rest_sit' else 100))
    if stem in REST:
        a, b = REST[stem][1:]; b = n-10 if b is None else min(b, n-10); acts.append((REST[stem][0], a, a+6, a+6, b))
    if stem == 'rest_sitdown':
        r = next(i for i in range(n) if c['hips'][i, 1] < .3); acts.append(('sit', 0, 8, r, r+14))
    if stem == 'rest_kneelsit':
        h = c['hips'][:, 1]; r = next(i for i in range(n) if h[i] < .2); a = max(i for i in range(r) if h[i] > .42); acts.append(('kneel-sit', a, a+8, (a+r)//2, r+8))
    if stem == 'rest_standup':
        low = c['hips'][:, 1] < .3; a = int(np.flatnonzero(low)[-1]) if low.any() else 0; up = next((i for i in range(a, n) if c['hips'][i, 1] > .88), n-6); acts.append(('getup', max(0, a-22), max(0, a-10), (a+up)//2, up))
    # Whoever stays where he is has done with it when both boots are down and his chest no longer travels. Whoever gets up to go is done with it once his legs carry him: from there any stride of the right speed will do.
    moves = np.max([np.linalg.norm(np.gradient(c['p'][:, I[b]], axis=0), axis=-1)*FPS/w for b, w in (('FootL', .3), ('FootR', .3), ('Chest', .12))], 0) > 1
    for i, (label, x, enter, mark, to) in enumerate(acts):
        if stem in SPOT and label in ('kneel', 'prone', 'kneel-prone', 'prone-kneel', 'rise', 'prone-rise'): to = max([to]+[f+1 for f in range(to, min(n-2, to+20)) if moves[f:f+3].all()]); acts[i] = (label, x, enter, mark, to)
        if stem != 'bent_start' and label in ('rise', 'prone-rise', 'kneel-run', 'kneel-rush', 'kneel-walk', 'prone-run', 'prone-rush'):
            stays = label.endswith('rise'); up = next((f for f in range(max(enter, 0), n-6) if lv[f] == 0 and c['hips'][f, 1] > (.86 if stays else .78)), to); acts[i] = (label, x, enter, min(up, to), to) if stays else (label, x, enter, min(mark, up), min(to, up+2))
    # Behind a wall his boots go where there is room for them, so any kneeling man will do there. In the open his legs have to be right.
    if 'kneel' in uses: uses['behind'] = uses['kneel']
    if 'prone' in uses: uses['prone'] = uses['proneaim'] = uses['prone'] & c['lies']   # he stays down in it only once his boots lie
    for k, mask in (('kneel', knelt), ('kneelaim', knelt), ('idle', square), ('aim', square & (c['hips'][:, 1] > .815)), ('easekneel', np.maximum(near['out'], far['out']) < .38)):
        if k in uses: uses[k] = uses[k] & mask
    acts += [('shelter', *a[1:]) for a in acts if a[0] == 'kneel']
    acts = [a for a in acts if a[0] != 'kneel' or near['ahead'][min(a[4], n-1)] > .05 and abs(near['turn'][min(a[4], n-1)]) < 40 and near['knee'][min(a[4], n-1)] > .3 and far['knee'][min(a[4], n-1)] < .3]
    steps, jolt, pace = stride(c)
    if steps > (3.8 if pace < 5 else 4.05) or jolt > 34:
        for k in ('go', 'low', 'calm'):
            if k in uses: uses[k] = uses[k] & (v < 2.6)
        PATTER.append((name, round(float(steps), 2), int(jolt)))
    # who takes two seconds to get up is on his way to something else
    return uses, [a for a in acts if a[4] > a[1] and not (a[0] == 'rise' and a[4]-a[1] > 60)]
PATTER = []
SPOT = ('kneel_down', 'kneel_up', 'knee_prone', 'prone_knee', 'stand_prone', 'prone_stand', 'aim_turn', 'aim_about', 'kneel_turn', 'kneel_about')
def anchored(c, acts):
    """On the spot the ground does not travel under him: his hips go to and fro over one point while his boots stand. What little there is between where he begins and ends is made good while neither boot bears him."""
    if not c['name'].startswith(SPOT) or not acts: return
    f, t = acts[0][1], acts[0][4]; f = max(f, 0); r = c['root']; s, e = np.median(r[max(0, f-3):f+1], 0), np.median(r[t:t+20], 0); w = np.zeros(c['n']); w[f:t] = np.where(c['held'][f:t].any(1) & (level(c['post'][f:t]) < 2), .1, 1); w = np.clip(np.cumsum(smooth(w, 2))/smooth(w, 2).sum(), 0, 1)
    c['root'] = s+(e-s)*w[:, None]; c['hips'] = qrot(about([0, 1., 0], -c['yaw']), c['p'][:, I['Hips']]-np.stack([c['root'][:, 0], 0*c['yaw'], c['root'][:, 1]], -1))
def jolts(c):
    """Frames where the generated body itself is thrown about: hips that change pace by more than 4 g."""
    h = c['p'][:, I['Hips']]; a = np.linalg.norm(h[2:]-2*h[1:-1]+h[:-2], axis=-1); return np.concatenate([[False], a > .045, [False]])
def played(c, at):
    """The take with its moments at other times: at says which moment of it every new frame shows."""
    at = at[:len(at)//2*2]; i = np.minimum(at.astype(int), c['n']-2); u = at-i; near = np.round(at).astype(int); c = dict(c)
    for k, a in c.items():
        if k in ('q', 'local'): c[k] = unit(a[i]*(1-u[:, None, None])+a[i+1]*u[:, None, None]*np.sign((a[i]*a[i+1]).sum(-1, keepdims=True)))
        elif k in ('held', 'busy', 'lies'): c[k] = a[near]
        elif k == 'post': c[k] = ''.join(a[j] for j in near)
        elif isinstance(a, np.ndarray): w = u.reshape((-1,)+(1,)*(a.ndim-1)); c[k] = a[i]*(1-w)+a[i+1]*w
    c['n'] = len(at); c['speed'] = np.linalg.norm(np.gradient(c['root'], axis=0), axis=-1)*FPS; return c
def paced(c, hips, chest, feet=9):
    """Lowering himself, or getting up, he is held up by his legs all the way, so the same movement can take any time from quick to slow. Quick takes are given the time that keeps hips, chest and feet under these speeds (m/s)."""
    v = lambda b: np.linalg.norm(np.gradient(c['p'][:, I[b]], axis=0), axis=-1)*FPS
    slow = smooth(np.maximum(1, np.maximum(np.maximum(v('Hips')/hips, v('Chest')/chest), np.maximum(v('FootL'), v('FootR'))/feet)), 3, mode='nearest'); t = np.concatenate([[0], np.cumsum((slow[1:]+slow[:-1])/2)])
    return played(c, np.interp(np.arange(int(t[-1])+1), t, np.arange(c['n'])))
def named(c, name, back=False, other=False):
    """The same take under another name, played the other way or by a man whose left is his right."""
    c = {k: v[::-1].copy() if back and isinstance(v, (np.ndarray, str)) and k != 'name' and not isinstance(v, str) else v[::-1] if back and k != 'name' and isinstance(v, str) else v for k, v in c.items()}; c['name'] = name
    if other:
        side = lambda names: [names.index(b[:-1]+dict(L='R', R='L')[b[-1]]) if b[:-1]+dict(L='R', R='L').get(b[-1], '?') in names else k for k, b in enumerate(names)]; w = side(list(rig.bones)); u = side(BONES); M, T = D([-1, 1, 1.]), D([1, -1, -1, 1.])
        c.update(p=c['p'][:, w]*M, q=c['q'][:, w]*T, local=c['local'][:, u]*T, hips=c['hips']*M, root=c['root']*[-1, 1], yaw=-c['yaw'], held=c['held'][:, [2, 3, 0, 1]], busy=c['busy'][:, ::-1], gun=0*c['gun'])
        if name.startswith('rest_'): c['busy'] = busy('rest_standup', c['p'], c['q'])
    return c
def stood(c, q, hand=None):
    """Where every joint is once some of them are turned another way. A left palm that had a place of its own (where, and how much it holds on to it) stays there as far as his arm goes."""
    def chain():
        P = c['p'].copy()
        for i, a in enumerate(rig.parents):
            if a >= 0: P[:, i] = P[:, a]+qrot(q[:, a], rig.offset[i])
        return P
    P = chain()
    if hand:
        wrist, turn, pole, w = hand; S = P[:, I['ArmL']]; elbow, end = bend(S, wrist, rig.arm, rig.forearm, pole); hinge = unit(np.cross(elbow-S, end-elbow))
        for bone, r in (('Arm', limb(hinge, elbow-S)), ('Forearm', limb(hinge, end-elbow)), ('Hand', turn)): q[:, I[bone+'L']] = slerp(q[:, I[bone+'L']], r, w)
        P = chain()
    c['p'], c['q'] = P, q; back = about([0, 1., 0], -c['yaw']); c['local'] = np.stack([qmul(back, q[:, 0]) if b == 'Hips' else qmul(qinv(q[:, rig.parents[I[b]]]), q[:, I[b]]) for b in BONES], 1); return c
def bowed(q, left, angle):
    """His trunk bent forward by so much more, his head less than the rest."""
    for b, k in [('Spine', .5), ('Chest', 1.), ('Neck', .8), ('Head', .45)]+[(b, 1.) for b in BONES[5:13]]: q[:, I[b]] = qmul(about(left, -k*angle), q[:, I[b]])
def upright(c, most=38, over=14):
    """The generator folds a man double when he gets down or up. One with armour on and a pack on his back cannot do that: past 38 degrees his trunk gives less and less, and never more than 14 more."""
    p, q = c['p'], c['q'].copy(); up = D([0, 1., 0]); left = qrot(about(up, c['yaw']), D([1., 0, 0])); u = qrot(q[:, I['Chest']], up); lean = np.degrees(np.arctan2((u*qrot(about(up, c['yaw']), D([0, 0, -1.]))).sum(-1), u[:, 1]))
    far = np.maximum(lean-most, 0); less = smooth(far-over*np.tanh(far/over), 2, mode='nearest'); wrist, elbow, S = p[:, I['HandL']].copy(), p[:, I['ForearmL']], p[:, I['ArmL']]; turn = q[:, I['HandL']].copy(); props = smooth(((wrist[:, 1] < .2) & c['busy'][:, 0]).astype(float), 3, mode='nearest'); bowed(q, left, -np.radians(less))
    return stood(c, q, (wrist, turn, elbow-(S+wrist)/2, props))
def leant(c, bow, hand):
    """Tired, with a pack on and nobody after him: on the way down, or up, he bows over the front knee, and unless he keeps both hands on the rifle he props his left one on that knee."""
    q, n = c['q'].copy(), c['n']; h = c['hips'][:, 1]; way = np.clip((h-h.min())/(h.max()-h.min()), 0, 1); up = D([0, 1., 0]); face = about(up, c['yaw']); left = qrot(face, D([1., 0, 0]))
    bowed(q, left, smooth(np.radians(bow)*np.clip(1.25*(1-way**2), 0, 1)*np.clip(way*2.2+.3, 0, 1), 3, mode='nearest')); c = stood(c, q); P = c['p']
    if not hand: return c
    thigh, knee, foot = (P[:, I[b+'L']] for b in ('Leg', 'Shin', 'Foot')); along = unit(knee-thigh); top = up+.35*unit((knee-foot)*[1, 0, 1]); top = unit(top-along*(top*along).sum(-1, keepdims=True)); palm = knee-along*.035+top*.085; fingers = unit(along-top*.25+left*-.25); wrist = palm-fingers*.072
    moves = np.flatnonzero(smooth(np.abs(np.gradient(h))*FPS, 2) > .06); t = np.arange(n); on = np.flatnonzero((np.linalg.norm(wrist-P[:, I['ArmL']], axis=-1) < .575) & (t > moves[0]-14) & (t < moves[-1]+9)); on = (t >= on[0]) & (t <= on[-1])
    c['busy'] = c['busy'].copy(); c['busy'][:, 0] = on; return stood(c, c['q'].copy(), (wrist, limb(top, fingers), unit(left*.9-up*.5+qrot(face, D([0, 0, .5]))), smooth(on.astype(float), 2, mode='nearest')))
# At rest nobody drops: which quick take, how fast his hips may go, how far he bows and whether a hand goes to the knee.
EASY = dict(easy_down=[('kneel_down-0', .40, 24, True), ('kneel_down-4', .46, 16, False), ('kneel_down-6', .36, 30, True), ('kneel_down-3', .43, 20, False)], easy_up=[('kneel_up-1', .50, 34, True), ('kneel_up-2', .54, 26, True), ('kneel_up-3', .50, 30, False)])
def tall(c):
    """Who stands and aims stands nearly straight: his front knee gives no more than 32 degrees. His hips come up by what is missing, his boots stay."""
    p, q, n = c['p'].copy(), c['q'].copy(), c['n']; v = np.linalg.norm(np.gradient(p[:, I['Hips']], axis=0), axis=-1)*FPS; k = (level(c['post']) == 0) & (smooth(v, 2) < .3); near, far = legs_at(c)
    if not k.any(): return c
    reach = lambda knee: np.sqrt(rig.leg**2+rig.shin**2+2*rig.leg*rig.shin*np.cos(np.radians(knee))); ankle = [p[:, I['Foot'+x]].copy() for x in 'LR']; most = []
    for x, a in zip('LR', ankle):   # how far his hips could go up until this knee gives only so much
        hip = p[:, I['Leg'+x]]; flat = np.sum(((hip-a)*[1, 0, 1])**2, -1); most.append([np.sqrt(np.maximum(reach(knee)**2-flat, 0))-(hip-a)[:, 1] for knee in (32, 12)])
    front = near['ahead'] >= far['ahead']; up = np.clip(np.where(front, most[0][0], most[1][0]), 0, None); t = np.arange(n); up = np.minimum(smooth(np.interp(t, t[k], up[k])*(smooth(k.astype(float), 3, mode='nearest')), 3, mode='nearest'), np.maximum(0, np.minimum(most[0][1], most[1][1])))
    if up.max() < .003: return c
    up = smooth(up, 1, mode='nearest'); rise = up[:, None]*[0, 1., 0]; c['hips'] = c['hips']+rise; p += rise[:, None]
    legs(p, q, p[:, I['Hips']].copy(), ankle, np.ones(n)); back = about([0, 1., 0], -c['yaw']); c['p'], c['q'] = p, q
    for b in ('LegL', 'ShinL', 'FootL', 'LegR', 'ShinR', 'FootR'): c['local'][:, BONES.index(b)] = qmul(qinv(q[:, rig.parents[I[b]]]), q[:, I[b]])
    return c
def restful(clips):
    """What he does in his own time when nobody is after him, made from the takes of the fight and from getting up off the ground."""
    by = {c['name']: c for c in clips}; out = [leant(paced(named(by[f], f'{stem}-{k}'), hips, 2.2*hips), bow, hand) for stem, takes in EASY.items() for k, (f, hips, bow, hand) in enumerate(takes)]
    return out+[paced(named(by[f'rest_standup-{f}'], f'rest_kneelsit-{k}', back=True), .4, .8, .9) for k, f in enumerate((2, 4))]
# A man across his shoulders: what he weighs with his kit (kg), how high over the carrier's hips and how far behind his back his centre lies (m, measured on the joined recording), and the carrier's own trunk, arms and kit with their height, then his legs. With his hips that far behind his boots (m) his trunk leans as far as it takes to keep the two of them over his boots.
MAN, UP, BEHIND, OWN, MID, LEGS, BACK = 95., .41, .093, 74., .30, 20., .03
def laden(c, name, low=.03):
    """The same walk with a man on his shoulders: bent forward until both are in balance, hips lower and further back, the boots where they were."""
    c = named(c, name); q, p, n = c['q'].copy(), c['p'].copy(), c['n']; a, b = MAN*UP+OWN*MID, MAN*BEHIND; bow = np.arcsin((MAN+OWN+LEGS)*BACK/np.hypot(a, b))+np.arctan2(b, a)
    up = D([0, 1., 0]); face = about(up, c['yaw']); left = qrot(face, D([1., 0, 0])); behind = qrot(face, D([0, 0, 1.])); ankle = [p[:, I['Foot'+x]].copy() for x in 'LR']; feet = [q[:, I[b+x]].copy() for x in 'LR' for b in ('Foot', 'Toe')]
    q[:, I['Hips']] = qmul(about(left, np.full(n, -.35*bow)), q[:, I['Hips']]); bowed(q, left, np.full(n, bow)); shift = behind*BACK-up*low; p += shift[:, None]; c['hips'] = c['hips']+D([0, -low, BACK]); legs(p, q, p[:, I['Hips']].copy(), ankle, np.ones(n))
    for k, x in enumerate(b+x for x in 'LR' for b in ('Foot', 'Toe')): q[:, I[x]] = feet[k]
    c['p'], c['busy'], c['gun'] = p, np.ones_like(c['busy']), 0*c['gun']; return stood(c, q)
WALKS = ('stroll-3', 'walk_fast-0', 'walk_a-1', 'walk_b-2', 'walk_t60-1', 'walk_t-60-1', 'walk_t135-1', 'walk_t-135-1')   # those which stay nearest to a walk at the pace of a man who carries another
RIGHT = ('rest_standup-3', 'rest_standup-4', 'rest_sitdown-1')   # they lean on the right hand, which has the rifle
def blow(c):
    """When he is struck and when his chest is on the ground, or None if he never gets there."""
    low = c['p'][:, I['Chest'], 1]; jolt = np.linalg.norm(np.diff(c['p'][:, I['Chest']], 2, axis=0), axis=-1)*FPS**2; hit = int(np.argmax(jolt[:max(10, c['n']//2)] > 8)); flat = np.flatnonzero(low < .34)
    if not len(flat): return None
    down = int(flat[0])
    if c['name'].startswith('shot_prone'): return hit, max(down, hit+12)   # he lies there already
    if 'struck' in c: return c['struck'], down
    stand = np.median(low[:20]); return max(3, max([i for i in range(down) if low[i] > stand-.07] or [3])-3), down   # the blow falls just before his chest starts down
TOPPLES = ('shot_sink', 'shot_tipr', 'shot_tipl', 'shot_right', 'shot_left')   # between two poses set by hand, so how long they take has to be asked of people
def toppled(c):
    """From losing his balance to the ground a standing person takes 0.715 to 1.2 s (Hsiao and Robinovitch 1998, Choi et al. 2015, as a review of protective arm reactions gives it; the papers themselves were not read). A body that topples from less high takes less, by the root of the height. A quicker take is given that time from the moment his chest sinks by 2 cm, and that is where he is struck."""
    low = smooth(c['p'][:, I['Chest'], 1], 1); top, end = np.median(low[:12]), low[-1]; land = next(i for i in range(len(low)) if low[i:].max() < end+.05); go = max(i for i in range(land) if low[i] > top-.02)
    k = max(1, .715*np.sqrt((top-end)/(1.18-end))*FPS/(land-go)); n = int(c['n']+(k-1)*(land-go)); t = np.arange(n, dtype=float); at = np.where(t < go, t, np.where(t < go+k*(land-go), go+(t-go)/k, land+t-go-k*(land-go))); return dict(played(c, np.minimum(at, c['n']-1.001)), struck=go)
def fallen(c, still=50):
    """Once he is down he stops moving of himself: his body runs out of motion and lies still so many frames after the blow."""
    if blow(c) is None: return c
    hit, down = blow(c); a = down+2; rest = max(hit+still, down+16); u = np.clip((np.arange(rest+14)-a)/(rest-a), 0, 1); return dict(played(c, np.minimum(np.where(np.arange(rest+14) < a, np.arange(rest+14), a+(rest-a)*(u-u*u/2)), c['n']-1.001)), rest=rest)
def bake(files, out, skip=POOR):
    files = [f for f in files if os.path.basename(f)[:-4] not in skip]
    with Pool(8) as p: clips = p.map(load, files)
    clips = [named(c, c['name'], other=True) if c['name'] in RIGHT else c for c in clips]; clips = [upright(c) if c['name'].startswith(('rest_standup', 'rest_sitdown')) else c for c in clips]; clips = [paced(c, .5, 1.1) if c['name'].startswith('rest_boot') else c for c in clips]; clips = [tall(c) if c['name'].startswith(('aim', 'kneel_up', 'prone_stand')) else c for c in clips]; clips += restful(clips)+[laden(c, f'laden-{WALKS.index(c["name"])}') for c in clips if c['name'] in WALKS]
    clips = [toppled(c) if c['name'].startswith(TOPPLES) else c for c in clips]; clips = [fallen(c) if c['name'].startswith(('shot_', 'collapse')) else c for c in clips]; b = Book(); dropped = []; idle = []
    for c in clips:
        bad = jolts(c)
        if bad.sum() > 8: dropped.append(c['name']); continue
        clear = np.ones(c['n'], bool)
        for j in np.flatnonzero(bad): clear[max(0, j-11):j+3] = False   # out of it before the body jolts
        u, a = rules(c); anchored(c, a)
        if not a and not any(m.any() for m in u.values()): idle.append(c['name']); continue   # nobody would ever play it
        b.add(c, {k: m & clear for k, m in u.items()}, a)
    print('dropped', dropped, 'unused', idle); print('not for running', PATTER)
    frames, size = b.write(out); print(len(b.clips), 'takes', frames, 'frames', round(frames/FPS/60, 1), 'min', round(size/1e6, 2), 'MB'); print({k: sum(int(((c['use'] & v) != 0).sum()) for c in b.clips) for k, v in SETS.items()}); print([(a[0], b.clips[a[1]]['name'])+a[2:] for a in b.acts])
if __name__ == '__main__':
    # A kind of take that was made again replaces the earlier ones of that kind.
    kind = lambda f: os.path.basename(f).rsplit('-', 1)[0]; files = []
    for folder in sys.argv[2:]: fresh = sorted(glob.glob(folder+'/*.npz')); again = {kind(f) for f in fresh}; files = fresh+[f for f in files if kind(f) not in again]
    bake(files, sys.argv[1])
