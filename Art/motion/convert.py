"""Raw takes -> the same takes on the Holdfast skeleton: right-handed, boots set down and kept down, contacts labelled: convert.py clips/ 'takes/*.npz'."""
import sys, glob, os
from multiprocessing import Pool
from scipy.ndimage import gaussian_filter1d, maximum_filter1d
from body import *

rig = Rig(); SOURCE = SKELETON['source']; TPOSE = D(SOURCE['rest'])
SOMA = dict(Hips='Hips', Neck='Neck1', Head='Head', HeadEnd='HeadEnd', Chest='Chest', LegL='LeftLeg', ShinL='LeftShin', FootL='LeftFoot', ToeL='LeftToeBase', TipL='LeftToeEnd', LegR='RightLeg', ShinR='RightShin', FootR='RightFoot', ToeR='RightToeBase', TipR='RightToeEnd',
    ClavicleL='LeftShoulder', ArmL='LeftArm', ForearmL='LeftForeArm', HandL='LeftHand', ClavicleR='RightShoulder', ArmR='RightArm', ForearmR='RightForeArm', HandR='RightHand')
M = D([1, 1, -1.])                          # y up, +z forward, right-handed  <->  figure space, -z forward
BOOT, BALL, HEEL, FRONT, TIP = .095, .036, .06, .112, .052   # ankle and toe-joint height, heel behind and toe joint ahead of the ankle, toe tip ahead of its joint
def turned(R): return m2q(R*M[:, None]*M)   # the same turn seen in figure space
def ease(x, a, b): u = np.clip((x-a)/(b-a), 0, 1); return u*u*(3-2*u)
ANKLE, BALLS, REACH = .067, .0185, .133   # the same of the generated man, flat on the ground

def soma(path):
    """A generated take: 30 frames a second, turns already measured from a T-pose."""
    z = np.load(path); L, P = z['local'].astype(float), z['joints'].astype(float); G = np.zeros_like(L)
    for j, p in enumerate(SOURCE['parents']): G[:, j] = L[:, j] if p < 0 else G[:, p]@L[:, j]
    i = {b: SOURCE['names'].index(n) for b, n in SOMA.items()}; R = {b: G[:, k] for b, k in i.items()}; Pp = {b: P[:, k] for b, k in i.items()}; rest = {b: TPOSE[k] for b, k in i.items()}
    # The middle joint of a generated spine spins freely about itself (its neighbours undo it), so take the turn between the joints around it.
    s1, s2, s3 = (SOURCE['names'].index(n) for n in ('Spine1', 'Spine2', 'Chest')); R['Spine'] = q2m(slerp(m2q(G[:, s1]), m2q(G[:, s3]), .5)); Pp['Spine'] = P[:, s2]; rest['Spine'] = TPOSE[s2]
    return dict(P=Pp, R=R, rest=rest, fps=30, contacts=z['contacts'], prompt=str(z['prompt']), joints=P, G=G)
def q2m(q):
    x, y, z, w = np.moveaxis(q, -1, 0); return np.stack([1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w), 2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w), 2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)], -1).reshape(q.shape[:-1]+(3, 3))


def mirror(t):
    """The same take by a man who uses the other hand."""
    m = np.array([-1, 1, 1.]); other = lambda b: b[:-1]+{'L': 'R', 'R': 'L'}[b[-1]] if b[-1] in 'LR' and b not in ('Hips',) else b
    out = dict(t, P={other(b): v*m for b, v in t['P'].items()}, R={other(b): v*m[:, None]*m for b, v in t['R'].items()}, rest={other(b): v*m for b, v in t['rest'].items()})
    if 'contacts' in t: out['contacts'] = t['contacts'][:, [3, 4, 5, 0, 1, 2]]
    out.pop('joints', None); out.pop('G', None); return out
def holds_left(t):
    """Whether the left hand is the one at the trigger: it sits nearer the chest than the right, along where he faces."""
    f = t['R']['Chest'][:, :, 2]; gap = np.linalg.norm(t['P']['HandL']-t['P']['HandR'], axis=-1); ahead = ((t['P']['HandR']-t['P']['HandL'])*f).sum(-1); ok = gap < .5; return bool(ok.sum() > .3*len(ok) and np.median(ahead[ok]) > .03)

def boot(t, side, k):
    """Our ankle and boot turn: heel on his heel while his toes are up, ball on his ball while his heel is up."""
    a, b = t['P']['Foot'+side]*M*k, t['P']['Toe'+side]*M*k; F = turned(t['R']['Foot'+side])
    up, fw = qrot(F, [0, 1., 0]), qrot(F, [0, 0, -1.]); heel = a-up*ANKLE-fw*(HEEL-(REACH-FRONT)); byheel = heel+up*BOOT+fw*HEEL; ball = b-up*(BALLS-BALL); byball = ball+up*(BOOT-BALL)-fw*FRONT
    pitch = np.degrees(np.arcsin(np.clip(fw[:, 1], -1, 1))); w = ease(pitch, -8, 8)[:, None]; return byball*(1-w)+byheel*w, F

def toes(ankle, F, bend):
    """Toe turn: as he bends it, but never through the ground."""
    up, fw = qrot(F, [0, 1., 0]), qrot(F, [0, 0, -1.]); joint = ankle-up*(BOOT-BALL)+fw*FRONT; h = joint[:, 1]; side = unit(np.cross(fw, [0, 1., 0])); pitch = np.arcsin(np.clip(fw[:, 1], -1, 1))+bend
    r = np.hypot(BALL, TIP); least = np.arcsin(np.clip(-(np.maximum(h, 0))/r, -1, 1))+np.arctan2(BALL, TIP); near = h < r; pitch = np.where(near, np.maximum(pitch, least), pitch); return qmul(about(side, pitch-np.arcsin(np.clip(fw[:, 1], -1, 1))), F)

def points(ankle, F, toe):
    """Heel, ball and tip of a boot whose turn is F (level = flat), with the toe's own turn."""
    up, fw = qrot(F, [0, 1., 0]), qrot(F, [0, 0, -1.]); joint = ankle-up*(BOOT-BALL)+fw*FRONT; return ankle-up*BOOT-fw*HEEL, joint-qrot(toe, [0, 1., 0])*BALL, joint-qrot(toe, [0, 1., 0])*BALL+qrot(toe, [0, 0, -1.])*TIP

def spans(mask, least=1):
    e = np.flatnonzero(np.diff(np.concatenate([[0], mask.astype(int), [0]]))); return [(a, b) for a, b in zip(e[::2], e[1::2]) if b-a >= least]

def strides(ankle, F, pace, fps=30):
    """A running boot bears him from the moment it stops to the moment it starts again. The generator marks hardly any of that, so it is read off the motion: the slowest moment of each stride near the ground and what belongs to it, for as long as men really stand on one boot at that pace."""
    n = len(ankle); up, fw = qrot(F, [0, 1., 0]), qrot(F, [0, 0, -1.]); joint = ankle-up*(BOOT-BALL)+fw*FRONT; speed = np.linalg.norm(np.gradient(joint[:, [0, 2]], axis=0), axis=-1)*fps; high = np.maximum(joint[:, 1]-BALL, 0)
    slow = [a for a in range(1, n-1) if pace[a] > 2.1 and speed[a] == speed[max(0, a-5):a+6].min() and speed[a] < .55*pace[a] and high[a] < .08]; stride = np.median([b-a for a, b in zip(slow, slow[1:]) if b-a < 32] or [22]); cost = speed/np.maximum(pace, 1)+high/.05; on = np.zeros(n, bool); at = np.full(n, -1)
    for a in slow:
        want = int(round(np.interp(pace[a], [2.2, 3.5, 5, 6], [.40, .34, .29, .27])*stride)); lo = hi = a
        while True:
            l, h = cost[lo-1] if lo > 0 else 9, cost[hi+1] if hi+1 < n else 9; c = min(l, h)
            if c > (1.25 if hi-lo+1 < want else .22) or hi-lo > 13: break
            if l < h: lo -= 1
            else: hi += 1
        on[lo:hi+1] = True; at[lo:hi+1] = a
    return on, at

def plant(ankle, F, flags, pace, fps=30):
    """Hold each planted boot exactly still: rolling on the heel, flat, then rolling on the ball. In between, carry the correction smoothly across the swing."""
    runs, slowest = strides(ankle, F, pace, fps)
    n = len(ankle); up, fw = qrot(F, [0, 1., 0]), qrot(F, [0, 0, -1.]); pitch = np.arcsin(np.clip(fw[:, 1], -1, 1)); yaw = np.unwrap(np.arctan2(-fw[:, 0], -fw[:, 2])); level = about([0, 1., 0], yaw); roll = rotvec(qmul(qinv(level), F))
    heel = ankle-up*BOOT-fw*HEEL; ball = ankle-up*BOOT+fw*FRONT; joint = ankle-up*(BOOT-BALL)+fw*FRONT; speed = lambda p: np.linalg.norm(np.gradient(p, axis=0), axis=-1)*fps
    onheel = flags[:, 0] & (heel[:, 1] < .05) & (speed(heel) < .9); onball = flags[:, 1] & (ball[:, 1] < .05) & (speed(ball) < .9); on = (onheel | onball) & (pace < 2.1) | runs
    for a, b in spans(~on): # a flicker is not a step
        if b-a <= 2 and a > 0 and b < n: on[a:b] = True
    segs = []
    for a, b in spans(on, 3):
        cut = [a]; anchor = ball[a]   # a boot that shuffles while touching is several plants
        for f in range(a+1, b):
            if slowest[f] >= 0 or slowest[f-1] >= 0:
                if slowest[f] != slowest[f-1] and min(slowest[f], slowest[f-1]) >= 0: cut.append(f)
            elif np.linalg.norm((ball[f]-anchor)[[0, 2]]) > .07 and pitch[f] > -.25: cut.append(f); anchor = ball[f]
        segs += [(x, y) for x, y in zip(cut, cut[1:]+[b]) if y-x >= 3]
    A, G, held = ankle.copy(), F.copy(), np.zeros((n, 2), bool); done = []; spot = np.full((n, 3), np.nan)
    for a, b in segs:
        s = slice(a, b); w = np.exp(-(pitch[s]/.12)**2)*np.exp(-(speed(ankle)[s]/.25)**2)+1e-4; w /= w.sum(); y0 = (yaw[s]*w).sum(); f0 = D([-np.sin(y0), 0, -np.cos(y0)])
        mid = ((ankle[s]*[1, 0, 1])*w[:, None]).sum(0); th = pitch[s].copy(); th[np.abs(th) < .02] = 0; run = runs[s].any()
        if run:   # he stands where the ball of his foot came to rest
            k = np.exp(-(speed(joint)[s]/.35)**2)+1e-6; k /= k.sum(); y0 = (yaw[s]*k).sum(); f0 = D([-np.sin(y0), 0, -np.cos(y0)]); mid = ((joint[s]*[1, 0, 1])*k[:, None]).sum(0)-f0*FRONT
        H, B = mid-f0*HEEL, mid+f0*FRONT
        # Lying and crawling feet are not flat on the ground: only hold what stands.
        if np.abs(np.median(th)) > (1.1 if run else .6): continue
        flat = np.abs(th) < .06; first = np.argmax(flat) if flat.any() else (len(th) if th.mean() > 0 else 0)
        th = np.where((np.arange(b-a) < first) & ~run, np.maximum(th, 0), th); last = len(th)-np.argmax(flat[::-1]) if flat.any() else 0; th = np.where((np.arange(b-a) >= first) & (np.arange(b-a) < last), th*ease(np.abs(th), .05, .2), th)
        side = np.cross(f0, [0, 1., 0]); T = qmul(about(side, th), np.broadcast_to(about([0, 1., 0], y0), (b-a, 4))); u, v = qrot(T, [0, 1., 0]), qrot(T, [0, 0, -1.])
        A[s] = np.where(th[:, None] >= 0, H+u*BOOT+v*HEEL, B+u*BOOT-v*FRONT); G[s] = T; held[s, 0] = th > -.05; held[s, 1] = th < .05; spot[s] = [mid[0], mid[2], y0]; done.append((a, b))
    # Corrections cross the swings along a smooth curve, then nothing may dip under the ground.
    d = A-ankle; r = rotvec(qmul(G, qinv(F))); known = np.zeros(n, bool)
    for a, b in done: known[a:b] = True
    if known.any():
        k = np.flatnonzero(known)
        for a, b in spans(~known):
            l, h = a-1, b
            if l < 0: t = ease(np.arange(a, b), b-8, b)[:, None]; d[a:b] = d[h]*t; r[a:b] = r[h]*t
            elif h >= n: t = 1-ease(np.arange(a, b), a-1, a+7)[:, None]; d[a:b] = d[l]*t; r[a:b] = r[l]*t
            else: t = ease(np.arange(a, b), l, h)[:, None]; d[a:b] = d[l]*(1-t)+d[h]*t; r[a:b] = r[l]*(1-t)+r[h]*t
    A = ankle+d; G = qmul(fromvec(r), F); return A, G, held, spot

def clip(path):
    t = soma(path); z = np.load(path); own = {k: z[k] for k in ('face', 'marks') if k in z.files}; left = not own and holds_left(t); t = mirror(t) if left else t; Q = turned(t['R']['Hips']); k = (rig.leg+rig.shin)/.854; made = {}; hip = t['P']['Hips'][:, [0, 2]]*k; pace = np.convolve(np.pad(np.linalg.norm(np.gradient(hip, axis=0), axis=-1)*30, 5, mode='edge'), np.ones(11)/11, 'valid')
    for i, s in enumerate('LR'):
        A, F = boot(t, s, k); fl = t['contacts'][:, i*3:i*3+3].astype(bool); made[s] = plant(A, F, np.stack([fl[:, 0], fl[:, 1] | fl[:, 2]], -1), pace)
    pose = pose_of(t, made, k); return dict(pose=pose.astype(np.float32), held=np.concatenate([made['L'][2], made['R'][2]], 1), spot=np.stack([made['L'][3], made['R'][3]], 1).astype(np.float32), fps=30, prompt=t['prompt'], mirrored=left, **own)

def pose_of(t, made, k):
    """Every bone turned as his is, on legs that reach the boots already decided."""
    Q = {b: turned(R) for b, R in t['R'].items()}; n = len(Q['Hips']); P = {b: v*M*k for b, v in t['P'].items()}; q = {b: Q[b] for b in ('Hips', 'Spine', 'Chest', 'Neck', 'Head')}; hips = (P['LegL']+P['LegR'])/2+[0, BOOT-ANKLE, 0]
    for side, sign in (('L', 1), ('R', -1)):
        for b in ('Clavicle', 'Arm', 'Forearm', 'Hand'): q[b+side] = qmul(Q[b+side], rig.tee[b+side])
    # A straight leg that cannot reach its boot takes the pelvis down a little instead of popping.
    need = np.zeros(n)
    for side, sign in (('L', 1), ('R', -1)):
        hip = hips+qrot(q['Hips'], D([.098*sign, 0, 0])); v = hip-made[side][0]; far = np.linalg.norm(v, axis=-1); most = .853; flat = np.linalg.norm(v[:, [0, 2]], axis=-1); need = np.maximum(need, np.where((far > most) & (v[:, 1] > .3), v[:, 1]-np.sqrt(np.maximum(most**2-flat**2, .01)), 0))
    hips = hips-np.stack([0*need, gaussian_filter1d(maximum_filter1d(need, 5), 2, mode='nearest'), 0*need], -1)
    for side, sign in (('L', 1), ('R', -1)):
        ankle, F = made[side][:2]; hip = hips+qrot(q['Hips'], D([.098*sign, 0, 0])); mid = (P['Leg'+side]+P['Foot'+side])/2; pole = P['Shin'+side]-mid; w = ease(np.linalg.norm(pole, axis=-1, keepdims=True), .02, .1); ahead = unit(qrot(q['Hips'], [0, 0, -1.])+qrot(F, [0, 0, -1.])); pole = unit(unit(pole)*w+ahead*(1-w))
        knee, foot = bend(hip, ankle, rig.leg, rig.shin, pole); hinge = np.cross(knee-hip, pole); like = qrot(slerp(q['Hips'], F, .5), [1., 0, 0]); hinge = unit(hinge)*np.sign((hinge*like).sum(-1, keepdims=True))
        q['Leg'+side], q['Shin'+side] = limb(hinge, knee-hip), limb(hinge, foot-knee); q['Foot'+side] = qmul(F, rig.tee['Foot'+side]); bent = rotvec(qmul(qinv(turned(t['R']['Foot'+side])), turned(t['R']['Toe'+side])))[:, 0]; q['Toe'+side] = qmul(toes(foot, F, bent), rig.tee['Toe'+side])
    out = np.zeros((n, len(rig.bones), 7)); out[..., 3:] = rig.rest[:, 3:7]; out[..., :3] = rig.offset
    for b, i in rig.i.items():
        if b == 'Hips': out[:, i, :3] = hips; out[:, i, 3:] = q['Hips']
        elif b in q: out[:, i, 3:] = qmul(qinv(q[rig.bones[rig.parents[i]]]), q[b])
    return out

def one(a):
    src, dst = a
    try: c = clip(src); np.savez(dst, **c); return os.path.basename(dst), c['mirrored'], len(c['pose'])
    except Exception as e: return os.path.basename(dst), 'FAILED '+repr(e), 0
if __name__ == '__main__':
    out = sys.argv[1]; os.makedirs(out, exist_ok=True); todo = [(f, out+'/'+os.path.basename(f)) for d in sys.argv[2:] for f in sorted(glob.glob(d)) if not os.path.exists(out+'/'+os.path.basename(f)) or os.path.getmtime(out+'/'+os.path.basename(f)) < os.path.getmtime(f)]
    with Pool(8) as p:
        for r in p.imap(one, todo): 
            if isinstance(r[1], str): print(r)
    print(len(todo), 'clips')
