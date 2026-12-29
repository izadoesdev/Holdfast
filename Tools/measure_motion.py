#!/usr/bin/env python3
"""Measure soldier motion from a pose stream alone: boots that slide, joints that jump, men who copy each other.

  python3 Tools/measure_motion.py before.json [after.json ...] [--json out.json] [--worst 6]

Reads fps, bones, parents, events and frames[frame][man][bone]=[x,y,z,qx,qy,qz,qw,scale] (world, metres, y up).
Optional: roles[man]; terrain={origin:[x0,z0],pitch,heights[iz][ix]}, split into triangles where u+v=1; and
walls=[[cx,baseY,cz,widthX,height,widthZ,yawDegrees],...], whose tops can be stood on. Nothing is read from the
build that produced the stream. An event labelled "Hit..." starts a window for that man until he lies still: being hit
and falling are reported apart, never as jumps or slides. The report names the version of this file by its hash.
Optional aims (or --aims FILE) lists each simulation aim sample and shot as {frame, man, stance, shot, moving}.
Use Stand, Crouch, Prone or Cover (raised fire over a lip), plus leftHanded=true for a mirrored rifle.
Optional eyecups[man] is the imported Prop/EyeCup local position in metres (zero if absent).
Repeat a row for simultaneous shots. With --check-aim, any missed stance mark fails the check.
The labels come from orders and launches, never from the animation selected to draw them.
"""
import argparse, hashlib, json
import numpy as np

SOLE, TOE = .095, .036          # ankle and toe joint heights over a flat sole, metres at scale 1
TOUCH = .008                    # a sole point nearer the ground than this is on it
SKIM, LAND = .5, .1             # captured walkers' heels and toes still travel this fast (m/s) this close to the ground for up to 0.1 s as they land and leave
JUMP_TURN, JUMP_MOVE = 10, 4    # one-frame change of a joint's turn (degrees) or of its travel (cm)
COPY = 6                        # joints within this many cm of a neighbour's look the same from play height
LIMBS = 'Hips Spine Chest Neck Head ClavicleL ArmL ForearmL HandL ClavicleR ArmR ForearmR HandR LegL ShinL FootL ToeL LegR ShinR FootR ToeR'.split()
SHAPE = 'Head Chest ArmL ForearmL HandL ArmR ForearmR HandR ShinL FootL ShinR FootR'.split()
UPPER = 'Head Chest ArmL ForearmL HandL ArmR ForearmR HandR'.split()

VERSION = hashlib.sha256(open(__file__, 'rb').read()).hexdigest()[:12]

def turn(q, v):
    v = np.broadcast_to(np.asarray(v, float), q.shape[:-1]+(3,)); u, w = q[..., :3], q[..., 3:]
    t = 2*np.cross(u, v)
    return v+w*t+np.cross(u, t)
def inv(q): return q*np.array([-1, -1, -1, 1.])
def mul(a, b):
    x, y, z, w = np.moveaxis(a, -1, 0); X, Y, Z, W = np.moveaxis(b, -1, 0)
    return np.stack([w*X+x*W+y*Z-z*Y, w*Y-x*Z+y*W+z*X, w*Z+x*Y-y*X+z*W, w*W-x*X-y*Y-z*Z], -1)
def spin(q):
    """Rotation vector in degrees, the short way round."""
    q = q*np.where(q[..., 3:] < 0, -1, 1); n = np.linalg.norm(q[..., :3], axis=-1, keepdims=True)
    return np.degrees(2*np.arctan2(n, q[..., 3:]))*q[..., :3]/np.maximum(n, 1e-9)
def flat(v): return v[..., [0, 2]]
def pct(a, p): return float(np.percentile(a, p)) if np.size(a) else float('nan')
def smooth(a, n):
    k = np.ones(n)/n; pad = np.pad(a, [(n//2, n-1-n//2)]+[(0, 0)]*(a.ndim-1), 'edge')
    return np.apply_along_axis(lambda x: np.convolve(x, k, 'valid'), 0, pad)
def runs(mask):
    edge = np.flatnonzero(np.diff(np.concatenate([[0], mask.astype(int), [0]])))
    return zip(edge[::2], edge[1::2])

class Stream:
    def __init__(s, path):
        d = json.load(open(path)); s.name = path; s.fps = d['fps']; s.bones = d['bones']; s.parents = d['parents']
        a = np.array(d['frames'], float); s.p, s.q, s.s = a[..., :3], a[..., 3:7], a[..., 7]
        s.q /= np.linalg.norm(s.q, axis=-1, keepdims=True)
        s.i = {b: k for k, b in enumerate(s.bones)}; s.F, s.M = a.shape[:2]
        s.events = sorted(d.get('events', []), key=lambda e: e['frame']); s.terrain = d.get('terrain'); s.walls = d.get('walls') or []
        s.skins = d.get('roles') or ['']*s.M
        s.roles = [str(r).replace('Rival', '') for r in s.skins]
        s.eyecups = d.get('eyecups')
        s.scale = s.s[..., s.i['Hips']]
        s.aims = d.get('aims')
        s.velocity = smooth(np.gradient(flat(s.at('Hips')), axis=0)*s.fps, max(3, s.fps//2)); s.speed = np.linalg.norm(s.velocity, axis=-1)
        hip = s.at('LegR')-s.at('LegL')   # across the pelvis
        s.facing = np.stack([-hip[..., 2], hip[..., 0]], -1); s.facing /= np.maximum(np.linalg.norm(s.facing, axis=-1, keepdims=True), 1e-6)
        s.able = np.ones((s.F, s.M), bool); s.struck = np.zeros((s.F, s.M), bool); s.hits = []
        for e in s.events:
            if not e['label'].startswith('Hit'): continue
            m, f = e.get('man', 0), e['frame']; s.able[f:, m] = False; body = s.p[f:, m]; pace = np.linalg.norm(np.diff(body, axis=0), axis=-1).max(-1)*s.fps
            calm = np.array([len(pace[k:k+s.fps//2]) >= s.fps//3 and (pace[k:k+s.fps//2] < .12).all() for k in range(len(pace))]); end = f+int(np.argmax(calm)) if calm.any() else s.F
            s.struck[f:end, m] = True; s.hits.append((m, f, end))
        s.sections = [(e['label'], e['frame'], (s.events[k+1]['frame'] if k+1 < len(s.events) else s.F)) for k, e in enumerate(s.events)] or [('All', 0, s.F)]
    def at(s, b): return s.p[:, :, s.i[b]]
    def way(s, b, v): return turn(s.q[:, :, s.i[b]], v)
    def floor(s, p):
        h = np.zeros(p.shape[:-1])
        if s.terrain:
            H = np.array(s.terrain['heights'], float); (x0, z0), pitch = s.terrain['origin'], s.terrain['pitch']; nz, nx = H.shape
            u, v = (p[..., 0]-x0)/pitch, (p[..., 2]-z0)/pitch; x, z = np.floor(u).astype(int), np.floor(v).astype(int); u, v = u-x, v-z
            far = u+v > 1; x, z, u, v = x+far, z+far, np.where(far, 1-u, u), np.where(far, 1-v, v); sign = np.where(far, -1, 1)
            node = lambda i, j: H[np.clip(j, 0, nz-1), np.clip(i, 0, nx-1)]
            h = node(x, z)*(1-u-v)+node(x+sign, z)*u+node(x, z+sign)*v
        for cx, base, cz, wx, height, wz, yaw in s.walls:
            c, n = np.cos(np.radians(yaw)), np.sin(np.radians(yaw)); dx, dz = p[..., 0]-cx, p[..., 2]-cz; top = base+height
            inside = (abs(c*dx-n*dz) < wx/2) & (abs(n*dx+c*dz) < wz/2) & (p[..., 1] > top-.12); h = np.where(inside, np.maximum(h, top), h)
        return h
    def label(s, f): return next((n for n, a, b in reversed(s.sections) if f >= a), s.sections[0][0])

def soles(s):
    """World heel, ball and toe tip of both boots: [frame, man, boot, point, 3]."""
    out = []
    for side in 'LR':
        k = s.scale[..., None]; ankle, toe = s.at('Foot'+side), s.at('Toe'+side)
        front, up = s.way('Foot'+side, [0, .885, .466]), s.way('Foot'+side, [0, -.466, .885])
        out.append(np.stack([ankle-up*SOLE*k-front*.06*k, toe+s.way('Toe'+side, [0, 0, -TOE])*k, toe+s.way('Toe'+side, [0, .052, -TOE])*k], 2))
    return np.stack(out, 2)

def boots(s, out):
    P = soles(s); h = P[..., 1]-s.floor(P); hips = s.at('Hips'); upright = (hips[..., 1]-s.floor(hips)) > .35*s.scale
    on = h < TOUCH*s.scale[..., None, None]; both = on[:-1] & on[1:]; step = flat(P[1:]-P[:-1])*100
    n = both.sum(-1); move = (step*both[..., None]).sum(-2)/np.maximum(n, 1)[..., None]
    found = []
    for m in range(s.M):
        for side in range(2):
            for a, b in runs((n[:, m, side] > 0) & upright[:-1, m] & s.able[:-1, m]):
                pace = np.linalg.norm(move[a:b, m, side], axis=-1)*s.fps/100; edge = round(LAND*s.fps); lead = pace[:edge] > SKIM; tail = pace[::-1][:edge] > SKIM
                a, b = a+(len(lead) if lead.all() else int(np.argmin(lead))), b-(len(tail) if tail.all() else int(np.argmin(tail)))   # a boot that keeps skating is still counted after that
                if b-a < 3: continue
                c = np.concatenate([[[0, 0]], np.cumsum(move[a:b, m, side], 0)]); span = np.linalg.norm(c[:, None]-c[None], axis=-1)
                i, j = np.unravel_index(np.argmax(span), span.shape)
                found.append((float(span.max()), float(np.linalg.norm(move[a:b, m, side], axis=-1).sum()), a+min(i, j), a+max(i, j), m, 'LR'[side]))
    out['boot_slide_cm'] = {'plants': len(found), 'median': pct([f[0] for f in found], 50), 'p95': pct([f[0] for f in found], 95), 'worst': max([f[0] for f in found], default=0),
        'over_1cm_%': 100*float(np.mean([f[0] > 1 for f in found])) if found else 0.}
    out['worst_slides'] = [dict(cm=f[0], man=f[4], boot=f[5], frames=[int(f[2]), int(f[3])], during=s.label(f[2])) for f in sorted(found, reverse=True)]
    low = -(h.min((-1, -2)))*100
    out['sole_under_ground_cm'] = {'p95': pct(np.maximum(low, 0), 95), 'worst': float(low.max())}
    # Whatever carries a moving man must hold still: the slowest boot, knee, hand or elbow on the ground.
    pts, near = [P.reshape(s.F, s.M, 6, 3)], [on.reshape(s.F, s.M, 6)]
    for b, r in (('ShinL', .065), ('ShinR', .065), ('ForearmL', .055), ('ForearmR', .055), ('HandL', .05), ('HandR', .05)):
        p = s.at(b); pts.append(p[:, :, None]); near.append(((p[..., 1]-s.floor(p)) < (r+.02)*s.scale)[:, :, None])
    pts, near = np.concatenate(pts, 2), np.concatenate(near, 2); v = np.linalg.norm(flat(np.diff(pts, axis=0)), axis=-1)*s.fps
    hold = near[:-1] & near[1:]; slowest = np.where(hold, v, np.inf).min(-1); moving = (s.speed[:-1] > .2) & s.able[:-1] & np.isfinite(slowest)
    out['carried_on_a_sliding_limb'] = {'share_of_moving_time_%': 100*float((slowest[moving] > .15).mean()) if moving.any() else 0., 'median_cm_s': pct(slowest[moving]*100, 50), 'p95_cm_s': pct(slowest[moving]*100, 95)}
    s.strikes = [[np.array([a for a, b in runs(on[:, m, side].any(-1)) if a > 0 and b-a > 3]) for side in range(2)] for m in range(s.M)]
    s.touching = on.any(-1); s.upright = upright

def joints(s, out):
    names = LIMBS+(['Prop'] if 'Prop' in s.i else []); k = [s.i[b] for b in names]
    local = np.stack([s.q[:, :, i] if s.parents[i] < 0 or s.bones[i] == 'Prop' else mul(inv(s.q[:, :, s.parents[i]]), s.q[:, :, i]) for i in k], 2)
    d = spin(mul(inv(local[:-1]), local[1:])); size = np.linalg.norm(d, axis=-1); jerk = np.linalg.norm(np.diff(d, axis=0), axis=-1)
    p = s.p[:, :, k]*100; hop = np.linalg.norm(p[2:]-2*p[1:-1]+p[:-2], axis=-1); hurt = s.struck[1:-1]|s.struck[2:]|s.struck[:-2]
    per = (s.fps/60)**2; bad = ((jerk*per > JUMP_TURN) | (hop*per > JUMP_MOVE)) & ~hurt[..., None]; live = ~hurt; minutes = live.sum()/s.fps/60
    out['joint_jumps'] = {'per_man_minute': float(bad.sum()/minutes), 'frames_with_one_%': 100*float(bad.any(-1)[live].mean()), 'largest_turn_in_a_frame_deg': float(np.where(hurt[..., None], 0, np.maximum(size[1:], size[:-1])).max()),
        'largest_change_of_turn_deg': float(np.where(hurt[..., None], 0, jerk).max()), 'largest_change_of_travel_cm': float(np.where(hurt[..., None], 0, hop).max()), 'roughness_deg': float(np.sqrt((jerk[live]**2).mean())*per)}
    rows = []; score = np.where(hurt[..., None], 0, np.maximum(jerk*per/JUMP_TURN, hop*per/JUMP_MOVE)); left = score.copy()
    while len(rows) < 40 and left.max() > 1:
        f, m, b = np.unravel_index(np.argmax(left), left.shape)
        rows.append(dict(man=int(m), joint=names[b], frame=int(f+1), turn_deg=float(max(size[f, m, b], size[f+1, m, b])), travel_cm=float(hop[f, m, b]), during=s.label(f)))
        left[max(0, f-5):f+6, m] = 0
    out['worst_jumps'] = rows; still = size.max(-1) < .02; out['dead_still_%'] = 100*float(still.mean()); s.jumps = bad
    # The blow itself: how soon the body answers, how hard, and how long until he is down and lying still.
    out['hits'] = []
    for m, f, end in s.hits:
        calm = jerk[max(0, f-15):f-1, m].max(-1) if f > 15 else np.zeros(1); answer = np.flatnonzero(jerk[f-1:end, m].max(-1) > max(1.5, calm.mean()+3*calm.std())); low = np.flatnonzero((s.at('Hips')[f:, m, 1]-s.floor(s.at('Hips')[f:, m])) < .35*s.scale[f:, m])
        out['hits'].append(dict(man=m, frame=f, answers_after_ms=float(answer[0]/s.fps*1000) if len(answer) else float('nan'), down_after_s=float(low[0]/s.fps) if len(low) else float('nan'), still_after_s=(end-f)/s.fps, largest_turn_in_a_frame_deg=float(size[f:max(f+1, end-1), m].max())))

def shape(s, joints, facing=False):
    """Joint offsets from the pelvis over height, plus a point down the weapon; optionally with the man turned to face +z."""
    pts = [s.at(b) for b in joints]
    if 'Prop' in s.i: pts.append(s.at('Prop')+s.way('Prop', [0, 0, -.5])*s.scale[..., None])
    v = (np.stack(pts, 2)-s.at('Hips')[:, :, None])/s.scale[..., None, None]*100
    if facing:
        c, n = s.facing[..., 1, None], s.facing[..., 0, None]
        v = np.stack([v[..., 0]*c-v[..., 2]*n, v[..., 1], v[..., 0]*n+v[..., 2]*c], -1)
    return v

def jobs(s):
    """What each man is doing, told from his body: role, standing/kneeling/lying and still/walking/running/sprinting."""
    hips = s.at('Hips'); tall = (hips[..., 1]-s.floor(hips))/s.scale; kind = {r: k for k, r in enumerate(dict.fromkeys(s.roles))}
    return np.digitize(tall, [.35, .72])*10+np.digitize(s.speed, [.25, 2.1, 4.2])+100*np.array([kind[r] for r in s.roles])[None]

def likeness(s, out):
    """How far a man's joints are from those of the most similar of his three nearest neighbours who do the same job at that moment."""
    if s.M < 2: return
    seen, turned = shape(s, SHAPE), shape(s, SHAPE, True); hips = flat(s.at('Hips')); job = jobs(s); take = np.arange(0, s.F, max(1, s.fps//10)); a, b = np.full((len(take), s.M), np.nan), np.full((len(take), s.M), np.nan)
    for t, f in enumerate(take):
        for m in range(s.M):
            gap = np.linalg.norm(hips[f]-hips[f, m], axis=-1); mates = [o for o in np.argsort(gap) if o != m and job[f, o] == job[f, m] and gap[o] < 10 and s.able[f, o]][:3]
            if not mates or not s.able[f, m]: continue
            a[t, m] = np.sqrt(((seen[f, mates]-seen[f, m])**2).sum(-1).mean(-1)).min(); b[t, m] = np.sqrt(((turned[f, mates]-turned[f, m])**2).sum(-1).mean(-1)).min()
    s.alike = (take, a); ok = np.isfinite(a)
    out['neighbours_doing_the_same_job'] = {'man_moments': int(ok.sum()), 'typical_gap_cm': pct(a[ok], 50), 'gap_facing_aside_cm': pct(b[ok], 50), 'has_a_copy_beside_him_%': 100*float((a[ok] < COPY).mean()) if ok.any() else float('nan'), 'joint_jumps_per_man_minute': out['joint_jumps']['per_man_minute'], 'roughness_deg': out['joint_jumps']['roughness_deg']}
    # Neighbours in step: the share of boot strikes that a neighbour's same boot matches within 50 ms.
    same = total = 0
    for m in range(s.M):
        for side in range(2):
            for f in s.strikes[m][side]:
                if s.speed[f, m] < .6: continue
                gap = np.linalg.norm(hips[f]-hips[f][m], axis=-1); gap[m] = np.inf
                for o in np.argsort(gap)[:min(3, s.M-1)]:
                    if s.speed[f, o] < .6: continue
                    x = s.strikes[o][side]; total += 1; same += bool(len(x) and abs(x-f).min() <= .05*s.fps)
    out['strikes_in_step_%'] = 100*same/total if total else float('nan')

def carriage(s, out, up):
    """What a man's body does with speed: lean, bounce, arms, weapon, step and how far the upper body departs from his walk."""
    accel = np.abs(np.gradient(s.speed, axis=0)*s.fps); bands = (('walk', .9, 1.9), ('run', 2.4, 4.1), ('sprint', 4.5, 9)); rows = {}; posture = {}
    trunk = s.at('Neck')-s.at('Hips'); level = s.at('Hips')[..., 1]-smooth(s.floor(s.at('Hips')), max(3, s.fps//2)); lean = np.degrees(np.arctan2((flat(trunk)*s.facing).sum(-1), trunk[..., 1]))
    side = np.stack([s.facing[..., 1], -s.facing[..., 0]], -1); roll = np.degrees(np.arctan2((flat(trunk)*side).sum(-1), trunk[..., 1]))
    muzzle = s.way('Prop', [0, 0, -1]) if 'Prop' in s.i else np.zeros_like(trunk); pitch = np.degrees(np.arcsin(np.clip(muzzle[..., 1], -1, 1)))
    for name, lo, hi in bands:
        ok = (s.speed > lo) & (s.speed < hi) & (accel < 1.2) & s.upright & s.able & (np.abs(lean) < 60); R = []
        for m in range(s.M):
            for a, b in runs(ok[:, m]):
                if b-a < .6*s.fps: continue
                w = slice(a, b); step = np.sort(np.concatenate([x[(x >= a) & (x < b)] for x in s.strikes[m]])); rate = s.fps/np.median(np.diff(step)) if len(step) > 2 else np.nan
                span = lambda v: pct(v, 97.5)-pct(v, 2.5)
                U = up[w, m]; sway = np.linalg.norm([span(U[:, -1, k]) for k in range(3)]); elbow = np.mean([np.linalg.norm([span(U[:, UPPER.index(e), k]) for k in range(3)]) for e in ('ForearmL', 'ForearmR')])
                R.append([b-a, s.speed[w, m].mean(), lean[w, m].mean(), span(lean[w, m]), span(roll[w, m]), span(level[w, m])*100, elbow, sway, pitch[w, m].mean(), rate, s.speed[w, m].mean()/rate, 100*(~s.touching[w, m].any(-1)).mean()])
                posture.setdefault((name, m), []).append(U.mean(0))
        if R:
            R = np.array(R); W = R[:, :1]; good = np.isfinite(R); mean = np.where(good, R, 0)*W
            v = mean.sum(0)/np.maximum((good*W).sum(0), 1e-9)
            rows[name] = dict(zip(['speed_m_s', 'lean_deg', 'lean_change_deg', 'side_sway_deg', 'hip_bounce_cm', 'elbow_travel_cm', 'weapon_travel_cm', 'muzzle_pitch_deg', 'steps_per_s', 'step_m', 'both_feet_off_%'], map(float, v[1:])))
    for a, b in (('walk', 'run'), ('run', 'sprint'), ('walk', 'sprint')):
        gap = [np.sqrt(((np.mean(posture[a, m], 0)-np.mean(posture[b, m], 0))**2).sum(-1).mean()) for m in range(s.M) if (a, m) in posture and (b, m) in posture]
        if gap: rows[f'{a}_to_{b}_upper_body_cm'] = float(np.mean(gap))
    out['carriage'] = rows

def sections(s, out, up):
    take, seen = getattr(s, 'alike', (None, None))
    hold = {}
    if 'Prop' in s.i:
        grip = inv(s.q[:, :, s.i['Prop']])
        for side in 'LR':
            hand = s.at('Hand'+side)
            palm = hand+(hand-s.at('Forearm'+side))*(.072/.27)
            hold[side] = turn(grip, palm-s.at('Prop'))/s.scale[..., None]*100
    rows = []
    last = None
    for name, a, b in s.sections:
        if b-a < 2: continue
        w = slice(a, b); mean = up[w].mean(0); row = dict(name=name, frames=[a, b])
        row['posture_change_cm'] = float(np.sqrt(((mean-last)**2).sum(-1).mean(-1)).mean()) if last is not None else 0.
        row['upper_body_travel_cm'] = float(np.mean([np.sqrt(((up[w, m]-mean[m])**2).sum(-1).mean()) for m in range(s.M)])); last = mean
        for side, contact in hold.items():
            g = contact[w]
            row[f'hand_{side}_leaves_weapon_cm'] = float(np.median(np.linalg.norm(g-np.median(g, 0), axis=-1).max(0)))
        if seen is not None:
            t = (take >= a) & (take < b); g = seen[t][np.isfinite(seen[t])]; row['same_job_gap_cm'] = pct(g, 50); row['copy_beside_%'] = 100*float((g < COPY).mean()) if g.size else float('nan')
        sl = [x['cm'] for x in out['worst_slides'] if a <= x['frames'][0] < b]; row['worst_slide_cm'] = max(sl, default=0.)
        row['jumps_per_man_minute'] = float(s.jumps[a:b-1].sum()/max(1, (~s.struck[a:b]).sum())*s.fps*60); rows.append(row)
    out['sections'] = rows

def aim_stance(s, out):
    """Compare the pelvis and planted leg with the actual bore. Positive yaw is to the shooter's right."""
    if s.aims is None: return
    shape = (s.F, s.M)
    posture = np.zeros(shape, int); shots = np.zeros(shape, int)
    moving = np.zeros(shape, bool); mirror = np.zeros(shape, bool)
    for a in s.aims:
        f, m = a['frame'], a['man']
        if not (0 <= f < s.F and 0 <= m < s.M): raise ValueError(f'aim outside stream: {a}')
        posture[f,m] = {'Stand':1, 'Crouch':2, 'Prone':3, 'Cover':4}[a['stance']]
        moving[f,m] = a['moving']; mirror[f,m] = a.get('leftHanded', False)
        shots[f,m] += a['shot']
    barrel = s.way('Prop', [0,0,-1])
    level = np.abs(barrel[...,1]) <= np.sin(np.radians(25))
    held = np.where(level & ~moving, posture, 0)
    changed = np.vstack([np.ones(s.M, bool), held[1:] != held[:-1]])
    frame = np.arange(s.F)[:,None]
    age = frame - np.maximum.accumulate(np.where(changed, frame, 0), axis=0)
    settled = (held > 0) & (age >= .6*s.fps)
    firing = shots > 0
    bore = flat(barrel)
    bore /= np.maximum(np.linalg.norm(bore, axis=-1, keepdims=True), 1e-8)
    def yaw(direction):
        x, z = np.moveaxis(direction, -1, 0)
        return np.degrees(np.arctan2(x*bore[...,1]-z*bore[...,0], (direction*bore).sum(-1)))
    def above(point): return point[...,1] - s.floor(point)
    def along(v): return (flat(v)*bore).sum(-1)
    def side(bone, front):
        return np.where((mirror == front)[...,None], s.at(bone+'R'), s.at(bone+'L'))

    hips = s.at('Hips'); angle = yaw(s.facing)*np.where(mirror, -1, 1)
    lead, rear = side('Foot', True), side('Foot', False)
    knee, raised = side('Shin', False), side('Shin', True)
    points = soles(s); ground = above(points)
    margins = np.abs(ground).max(axis=(2,3))
    forward = along(lead-hips)
    foot_yaw = np.abs(yaw(flat(side('Toe', True)-lead)))
    rearward = along(knee-rear)
    depth = np.minimum(ground.min(axis=(2,3)), above(knee)-.05)
    # Orders fix the stance. Only at a lip may he switch between a low watch
    # and a raised shot. Match the film review's 62 cm cut above the low boot.
    low_foot = np.minimum.reduce([s.at(k)[...,1] for k in ('FootL','ToeL','FootR','ToeR')])
    low_hold = (posture == 4) & (hips[...,1]-low_foot < .62)
    stands = (posture == 1) | ((posture == 4) & ~low_hold)
    kneels = (posture == 2) | low_hold
    # A change of support is allowed while taking aim. Once set, even a small turn
    # round one pinned toe moves the heel, so check the whole sole against the plant.
    travel = np.zeros(shape)
    for m in range(s.M):
        for a,b in runs(settled[:,m] & stands[:,m]):
            travel[a:b,m] = np.linalg.norm(points[a:b,m]-points[a,m], axis=-1).max(axis=(1,2))

    results = out['aim_stance'] = {}
    faults = []
    def check(label, mask, value, lo=-np.inf, hi=np.inf):
        if not mask.any(): return
        miss = np.maximum(lo-value, value-hi)
        bad = mask & (miss > 1e-5)
        results[label] = dict(samples=int(mask.sum()), failed=int(bad.sum()), shots=int(shots[mask].sum()),
                             failed_shots=int(shots[bad].sum()), median=pct(value[mask], 50))
        if bad.any():
            f,m = map(int,np.unravel_index(np.argmax(np.where(bad, miss, 0)), shape))
            faults.append(dict(check=label, frame=f, man=m, value=float(value[f,m]), shot=bool(firing[f,m])))
    def score(prefix, stand, kneel):
        check(prefix+'stand_hips_deg', stand, angle, 0, 45)
        check(prefix+'stand_height_cm', stand & ~moving, above(hips)*100, lo=80)
        check(prefix+'flat_soles_cm', stand & ~moving, margins*100, hi=100*TOUCH)
        check(prefix+'stand_foot_deg', stand, foot_yaw, hi=30)
        check(prefix+'kneel_hips_deg', kneel, angle, 10, 60)
        check(prefix+'foot_ahead_cm', kneel, forward*100, lo=25)
        check(prefix+'front_foot_deg', kneel, foot_yaw, hi=30)
        check(prefix+'knee_height_cm', kneel, above(knee)*100, 5, 12)
        check(prefix+'knee_raised_cm', kneel, above(raised)*100, lo=12)
        front_ground = np.where(mirror, ground[:,:,1].min(-1), ground[:,:,0].min(-1))
        check(prefix+'front_contact_cm', kneel, front_ground*100, hi=100*TOUCH)
        check(prefix+'heel_behind_knee_cm', kneel, rearward*100, lo=0)
        check(prefix+'clear_of_ground_cm', kneel, depth*100, lo=-.1)
    check('turn_deg', (posture > 0) & (posture != 3) & ~settled, np.abs(angle), hi=75)
    score('shot_', firing & stands, firing & kneels)
    score('held_', settled & stands, settled & kneels)
    check('held_still_cm', stands & settled, travel*100, hi=1)
    if s.eyecups is not None:
        # Measure the pupil on the drawn face against the imported rear rim.
        # The open sights and the 1P87 window have no fixed eye relief.
        cups = np.asarray(s.eyecups)
        rifle = np.any(cups != 0, axis=1) & np.array(['AntiArmor' not in k for k in s.skins])
        scoped = np.array([k.endswith('Sniper') or not k.startswith('Free') and
                           (not k.startswith('Rival') or 'Guard' in k) for k in s.skins])
        eye = np.broadcast_to([-.0315,.0815,-.1098], (*shape,3)).copy()
        eye[...,0][mirror] *= -1
        pupil = s.at('Head') + s.way('Head', eye)*s.s[...,s.i['Head'],None]
        offset = turn(inv(s.q[...,s.i['Prop'],:]), pupil-s.at('Prop')) - cups*s.s[...,s.i['Prop'],None]
        line = np.linalg.norm(offset[...,:2], axis=-1)
        relief = offset[...,2]
        for prefix, mask in [('shot_', firing & rifle), ('held_', settled & rifle)]:
            check(prefix+'pupil_cm', mask, 100*line, hi=3)
            check(prefix+'eye_relief_cm', mask & scoped, 100*relief, 5, 9)
            check(prefix+'sight_error_cm', mask, 100*np.maximum(line-.03,
                  np.where(scoped, np.abs(relief-.07)-.02, -np.inf)).clip(min=0), hi=0)
    out['worst_aims'] = faults
    out['aim_samples'] = dict(total=int((posture>0).sum()), shots=int(shots.sum()), held=int((settled & (held!=3)).sum()), prone=int((posture==3).sum()),
                               prone_shots=int(shots[posture==3].sum()))

def measure(path, aims=None):
    s = Stream(path); out = dict(stream=path, tool=VERSION, frames=s.F, men=s.M, fps=s.fps)
    if aims is not None: s.aims = aims
    aim_stance(s, out)
    boots(s, out); joints(s, out); likeness(s, out)
    up = shape(s, UPPER, True)
    carriage(s, out, up)
    sections(s, out, up)
    return out

def show(results, worst):
    def cell(v): return f'{v:.2f}' if isinstance(v, float) and abs(v) < 10 else f'{v:.0f}' if isinstance(v, (int, float)) else str(v)
    names = [r['stream'].split('/')[-1][:15] for r in results]; print(f'measure.py {VERSION}'); print(f"{'':44}"+''.join(f'{n:>16}' for n in names))
    print(f"{'frames x men':44}"+''.join(f"{str(r['frames'])+' x '+str(r['men']):>16}" for r in results))
    def rows(key):
        groups = [r.get(key) or {} for r in results]
        for k in dict.fromkeys(k for group in groups for k in group):
            first = next(group[k] for group in groups if k in group)
            if isinstance(first, dict):
                for j in first: print(f"  {k+' '+j:42}"+''.join(f"{cell(group.get(k, {}).get(j, float('nan'))):>16}" for group in groups))
            else: print(f"  {k:42}"+''.join(f"{cell(group.get(k, float('nan'))):>16}" for group in groups))
    for key in ('boot_slide_cm', 'sole_under_ground_cm', 'carried_on_a_sliding_limb', 'joint_jumps', 'neighbours_doing_the_same_job', 'carriage'): print(key.replace('_', ' ')); rows(key)
    for key in ('strikes_in_step_%', 'dead_still_%'): print(f"{key.replace('_', ' '):44}"+''.join(f"{cell(r.get(key, float('nan'))):>16}" for r in results))
    for r in results:
        if 'aim_stance' in r:
            print('\n'+r['stream'], 'aims', r['aim_samples'])
            worst_by_name = {x['check']: x for x in r['worst_aims']}
            for label, row in r['aim_stance'].items():
                x = worst_by_name.get(label)
                detail = f"worst {x['value']:.2f} man {x['man']} frame {x['frame']}" if x else ''
                print(f"  {label:21} median {row['median']:7.2f}  failed {row['failed']}/{row['samples']}  shots {row['failed_shots']}/{row['shots']}  {detail}")
        print('\n'+r['stream']); cols = [k for k in r['sections'][0] if k not in ('name', 'frames')]
        print(f"  {'section':10}{'frames':>12}"+''.join(f"{c.replace('_', ' '):>28}" for c in cols))
        for x in r['sections']: print(f"  {x['name']:10}{str(x['frames'][0])+'-'+str(x['frames'][1]):>12}"+''.join(f'{cell(x[c]):>28}' for c in cols))
        for x in r['hits']: print(f"  hit: man {x['man']} frame {x['frame']}: body answers after {x['answers_after_ms']:.0f} ms, down after {x['down_after_s']:.2f} s, still after {x['still_after_s']:.2f} s, fastest joint {x['largest_turn_in_a_frame_deg']:.0f} deg in a frame")
        print('  boots that slide furthest'); [print(f"    {x['cm']:6.1f} cm  man {x['man']} {x['boot']}  frames {x['frames'][0]}-{x['frames'][1]}  {x['during']}") for x in r['worst_slides'][:worst]]
        print('  joints that jump furthest'); [print(f"    {x['turn_deg']:6.1f} deg {x['travel_cm']:5.1f} cm  man {x['man']} {x['joint']:9} frame {x['frame']}  {x['during']}") for x in r['worst_jumps'][:worst]]

if __name__ == '__main__':
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    a.add_argument('stream', nargs='+'); a.add_argument('--json'); a.add_argument('--aims')
    a.add_argument('--worst', type=int, default=8); a.add_argument('--check-aim', action='store_true')
    a = a.parse_args()
    aims = json.load(open(a.aims)) if a.aims else None
    results = [measure(p, aims) for p in a.stream]; show(results, a.worst)
    if a.json: json.dump(results, open(a.json, 'w'), indent=1)
    if a.check_aim and any(not r.get('aim_stance') or r['worst_aims'] for r in results):
        raise SystemExit('Aim check failed or no upright aim samples supplied')
