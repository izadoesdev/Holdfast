"""The Holdfast skeleton in figure space (Unity axes, y up, -z forward, +x the man's left) and the maths to pose it."""
import json, numpy as np
from pathlib import Path
D = np.array
SKELETON = json.loads(Path(__file__).with_name('skeleton.json').read_text())   # the game's bones with their rest pose, and the generator's with its T-pose

# ---- quaternions [x, y, z, w] and matrices, any leading shape
def qmul(a, b):
    x, y, z, w = np.moveaxis(a, -1, 0); X, Y, Z, W = np.moveaxis(b, -1, 0)
    return np.stack([w*X+x*W+y*Z-z*Y, w*Y-x*Z+y*W+z*X, w*Z+x*Y-y*X+z*W, w*W-x*X-y*Y-z*Z], -1)
def qinv(q): return q*D([-1, -1, -1, 1.])
def qrot(q, v):
    v = np.broadcast_to(v, np.broadcast_shapes(q.shape[:-1]+(3,), np.shape(v))); u, w = q[..., :3], q[..., 3:]; t = 2*np.cross(u, v)
    return v+w*t+np.cross(u, t)
def unit(v): return v/np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)
def m2q(m):
    m = np.asarray(m); t = m[..., 0, 0]+m[..., 1, 1]+m[..., 2, 2]; x, y, z = m[..., 0, 0], m[..., 1, 1], m[..., 2, 2]
    q = np.stack([np.stack([1+x-y-z, m[..., 0, 1]+m[..., 1, 0], m[..., 0, 2]+m[..., 2, 0], m[..., 2, 1]-m[..., 1, 2]], -1), np.stack([m[..., 0, 1]+m[..., 1, 0], 1-x+y-z, m[..., 1, 2]+m[..., 2, 1], m[..., 0, 2]-m[..., 2, 0]], -1),
                  np.stack([m[..., 0, 2]+m[..., 2, 0], m[..., 1, 2]+m[..., 2, 1], 1-x-y+z, m[..., 1, 0]-m[..., 0, 1]], -1), np.stack([m[..., 2, 1]-m[..., 1, 2], m[..., 0, 2]-m[..., 2, 0], m[..., 1, 0]-m[..., 0, 1], 1+t], -1)], -2)
    k = np.argmax(np.stack([x-y-z, y-x-z, z-x-y, t], -1), -1); return unit(np.take_along_axis(q, k[..., None, None], -2)[..., 0, :])
def axes(x, y, z): return m2q(np.stack([D(x, float), D(y, float), D(z, float)], -1))
def about(axis, a):
    a = np.asarray(a, float)[..., None]/2; return np.concatenate([np.broadcast_to(unit(D(axis, float)), np.broadcast_shapes(a.shape[:-1], np.shape(axis)[:-1])+(3,))*np.sin(a), np.cos(a)], -1)
def between(a, b):
    a, b = unit(a), unit(b); return unit(np.concatenate([np.cross(a, b), 1+(a*b).sum(-1, keepdims=True)], -1))
def slerp(a, b, t):
    t = np.asarray(t, float); t = t[..., None] if t.ndim else t; d = (a*b).sum(-1, keepdims=True); b = np.where(d < 0, -b, b); d = np.clip(np.abs(d), 0, 1); th = np.arccos(d); s = np.sin(th)
    return unit(np.where(s < 1e-5, a+(b-a)*t, (np.sin((1-t)*th)*a+np.sin(t*th)*b)/np.maximum(s, 1e-9)))
def rotvec(q):
    q = q*np.where(q[..., 3:] < 0, -1, 1); n = np.linalg.norm(q[..., :3], axis=-1, keepdims=True); return 2*np.arctan2(n, q[..., 3:])*q[..., :3]/np.maximum(n, 1e-12)
def fromvec(v):
    a = np.linalg.norm(v, axis=-1, keepdims=True); return np.concatenate([v*np.where(a < 1e-8, .5, np.sin(a/2)/np.maximum(a, 1e-12)), np.cos(a/2)], -1)
def continuous(q, axis=0):
    q = np.moveaxis(q.copy(), axis, 0); s = np.sign((q[1:]*q[:-1]).sum(-1)); s[s == 0] = 1; q[1:] *= np.cumprod(s, 0)[..., None]; return np.moveaxis(q, 0, axis)

class Rig:
    def __init__(s):
        s.bones, s.parents = SKELETON['bones'], SKELETON['parents']; s.i = {b: k for k, b in enumerate(s.bones)}; s.rest = D(SKELETON['rest'], float); s.offset = s.rest[:, :3].copy(); s.offset[0] = 0
        # Axes of every bone with the man in a T, palms down, boots flat: y runs down the bone and limbs fold about x.
        L, U, F = D([1., 0, 0]), D([0., 1, 0]), D([0., 0, -1]); I = D([0, 0, 0, 1.]); s.tee = {b: I for b in ('Hips', 'Spine', 'Chest', 'Neck', 'Head')}
        for k, side in ((1, 'L'), (-1, 'R')):
            for b in ('Leg', 'Shin'): s.tee[b+side] = axes(L, -U, F)
            s.tee['Foot'+side] = axes(L, .885*F-.466*U, .466*F+.885*U); s.tee['Toe'+side] = axes(L, F, U)
            for b in ('Arm', 'Forearm', 'Hand'): s.tee[b+side] = axes(k*U, k*L, F)
            n = unit(D([.995*k, .099, 0])); s.tee['Clavicle'+side] = axes([.01, -.0985*k, .995*k], n, np.cross([.01, -.0985*k, .995*k], n))
        s.leg, s.shin, s.arm, s.forearm = .43, .425, .315, .27
    def world(s, local):
        """Local [..., 37, 7] to world positions and rotations."""
        p, q = [None]*len(s.bones), [None]*len(s.bones)
        for i, a in enumerate(s.parents):
            if a < 0: p[i], q[i] = local[..., i, :3], local[..., i, 3:7]
            else: p[i] = p[a]+qrot(q[a], local[..., i, :3]); q[i] = qmul(q[a], local[..., i, 3:7])
        return np.stack(p, -2), np.stack(q, -2)

def bend(a, target, l1, l2, pole):
    """Two-bone reach: the middle joint, with the limb folding towards pole (a direction)."""
    d = target-a; r = np.linalg.norm(d, axis=-1, keepdims=True); n = d/np.maximum(r, 1e-9); r = np.clip(r, abs(l1-l2)+1e-3, l1+l2-1e-4); x = (l1*l1-l2*l2+r*r)/(2*r); h = np.sqrt(np.maximum(l1*l1-x*x, 0))
    side = unit(pole-(pole*n).sum(-1, keepdims=True)*n); return a+n*x+side*h, a+n*r
def limb(x_like, y):
    """Rotation whose y runs along y and whose x stays as near x_like as it can."""
    y = unit(y); x = unit(x_like-(x_like*y).sum(-1, keepdims=True)*y); return m2q(np.stack([x, y, np.cross(x, y)], -1))
