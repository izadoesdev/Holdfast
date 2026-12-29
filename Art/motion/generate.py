"""Prompts and ground paths -> raw takes, on the CPU: generate.py takes/ [--list 2] [--part 0/4]. One NPZ per seed, 30 fps, the model's own 77 joints.
WORK holds kimodo/ (its source), weights/, text/ (the sentence encoder) and encode_many, built from the file beside this one. README.md names every version."""
import sys, json, time, os, argparse, zlib
from pathlib import Path
import numpy as np, torch
if not hasattr(torch.jit, 'script'): torch.jit.script = lambda f=None, **k: f if f is not None else (lambda g: g)
WORK = os.environ.get('WORK', '.'); sys.path.insert(0, WORK+'/kimodo')
from kimodo.sanitize import sanitize_text
SOURCE = 'nvidia/Kimodo-SOMA-RP-v1.2@0e3c89024d896064b6851201373f7834784a386b; nv-tlabs/kimodo@e1c219c99b4b94ba48be1fb6a1cbc64ecee4c954; text LocalAI-io/Llama-3-Kimodo-GGML@f583f3ee2b093f6d9ec524463b4152622abf11a6 Q8_0'

class Stored:
    """Text features computed beforehand by the Llama encoder, looked up by sentence."""
    def __init__(self, path): self.table = dict(np.load(path))
    def to(self, *a, **k): return self
    def eval(self): return self
    def __call__(self, texts):
        if isinstance(texts, str): texts = [texts]
        return torch.from_numpy(np.stack([self.table[t] if t else np.zeros(4096, np.float32) for t in texts])[:, None]).float(), [1]*len(texts)

def encode(prompts, store=WORK+'/text.npz'):
    import subprocess
    table = dict(np.load(store)) if os.path.exists(store) else {}
    want = [p for p in dict.fromkeys(sanitize_text(p) for p in prompts) if p and p not in table]
    if want:
        open(WORK+'/want.txt', 'w').write('\n'.join(want)+'\n')
        subprocess.run([WORK+'/encode_many', WORK+'/text/Llama-3-Kimodo-Q8_0.gguf', WORK+'/want.txt', WORK+'/want.f32'], check=True, stderr=subprocess.DEVNULL)
        v = np.fromfile(WORK+'/want.f32', np.float32).reshape(-1, 4096); assert len(v) == len(want)
        table.update(zip(want, v)); np.savez(store, **table)
    return store

def model(store):
    from kimodo.model.load_model import load_model
    os.environ['CHECKPOINT_DIR'] = WORK+'/weights'
    return load_model('Kimodo-SOMA-RP-v1.2', device='cpu', text_encoder=Stored(store))   # full precision: half of it turns into men who lurch

def ground_path(spec, n, rng, vary=.04):
    """Ground positions and headings for speed knots and turns, eased, with a little of a real man's unevenness."""
    t = np.arange(n)/30; k = np.array(spec['knots'], float); j = np.clip(np.searchsorted(k[:, 0], t, 'right')-1, 0, len(k)-2); u = np.clip((t-k[j, 0])/np.maximum(k[j+1, 0]-k[j, 0], 1e-6), 0, 1)
    v = (k[j, 1]+(k[j+1, 1]-k[j, 1])*(u*u*(3-2*u)))*(1+vary*rng.normal()); a = np.zeros(n)
    for start, span, degrees in spec['turns']:
        u = np.clip((t-start)/span, 0, 1); a += np.radians(degrees)*u*u*(3-2*u)
    d = np.stack([np.sin(a), np.cos(a)], -1)*v[:, None]/30
    return np.concatenate([[[0, 0]], np.cumsum((d[1:]+d[:-1])/2, 0)]).astype(np.float32), a

def keyed(j, seed): z = np.load(f"{j['keys']}/{j['name']}-{seed}.npz"); return {k: z[k] for k in z.files}
def heading(j, seed):
    """Where his hips point in the first frame: as the first key has them if it is there, and otherwise as the job says."""
    z = keyed(j, seed) if j.get('keys') else None
    if z is None or z['frames'][0] > 5: return float(np.radians(j.get('face') or 0))
    ahead = z['local'][0, 0]@np.array([0, 0, 1.]); return float(np.arctan2(ahead[0], ahead[2]))
def constraints(m, j, n, rng, seed=0):
    from kimodo.constraints import Root2DConstraintSet, FullBodyConstraintSet
    out, on, end = [], np.arange(n), np.zeros(2); z = keyed(j, seed) if j.get('keys') else None
    if j.get('path'):
        p, a = ground_path(j['path'], n, rng); face = None
        if j.get('face') is not None: h = a+np.radians(j['face']); face = np.stack([np.cos(h), np.sin(h)], -1).astype(np.float32)
        if z is not None: end = p[-1]*(j.get('at') == 'end'); on = on[(on < z['frames'].min()) | (on > z['frames'].max())]   # between his keys the keys say where he is
        out.append(Root2DConstraintSet(m.skeleton, torch.from_numpy(on), torch.from_numpy(p[on]), global_root_heading=None if face is None else torch.from_numpy(face[on])))
    if z is not None:   # whole poses at the moments that matter, author.py
        from kimodo.geometry import matrix_to_axis_angle
        k = z['frames'] < n; root = z['root'][k].copy(); root[:, [0, 2]] += end
        out.append(FullBodyConstraintSet.from_dict(m.skeleton, dict(frame_indices=z['frames'][k].tolist(), local_joints_rot=matrix_to_axis_angle(torch.from_numpy(z['local'][k])).tolist(), root_positions=root.tolist())))
    return out

if __name__ == '__main__':
    a = argparse.ArgumentParser(); a.add_argument('out'); a.add_argument('--list', type=int, default=0); a.add_argument('--jobs'); a.add_argument('--steps', type=int, default=50); a.add_argument('--batch', type=int, default=4); a.add_argument('--part', default='0/1'); a.add_argument('--threads', type=int, default=16); a.add_argument('--encode', action='store_true'); a = a.parse_args()
    torch.set_num_threads(a.threads); jobs = json.loads(Path(a.jobs).read_text()) if a.jobs else json.loads(Path(__file__).with_name('prompts.json').read_text())[a.list]; t = time.time(); store = encode([j['prompt'] for j in jobs]); print('text', round(time.time()-t, 1), flush=True)
    if a.encode: sys.exit()
    m = model(store); os.makedirs(a.out, exist_ok=True); part, parts = map(int, a.part.split('/'))
    todo = [(s, j['seconds'], j['name'], j) for j in jobs for s in range(j.get('seeds', 1))]; blocks = [sorted(todo[k:k+48], key=lambda x: x[1]) for k in range(0, len(todo), 48)]; todo = [b[k:k+a.batch] for b in blocks for k in range(0, len(b), a.batch)][part::parts]
    for group in todo:
        if all(os.path.exists(f"{a.out}/{name}-{s}.npz") for s, _, name, j in group): continue
        t = time.time(); seed = zlib.crc32(' '.join(f'{name}-{s}' for s, _, name, _ in group).encode()); torch.manual_seed(seed); rng = np.random.default_rng(seed)
        frames = [int(round(j['seconds']*30)) for s, _, _, j in group]; held = [constraints(m, j, n, rng, s) for n, (s, _, _, j) in zip(frames, group)]; first = torch.tensor([heading(j, s) for s, _, _, j in group])
        with torch.inference_mode(): out = m([j['prompt'] for s, _, _, j in group], frames, a.steps, constraint_lst=held if any(held) else [], first_heading_angle=first, return_numpy=True, progress_bar=lambda x: x)
        for i, (n, (s, _, name, j)) in enumerate(zip(frames, group)):
            np.savez_compressed(f"{a.out}/{name}-{s}.npz", prompt=j['prompt'], source=SOURCE, seed=seed, slot=i, steps=a.steps, local=out['local_rot_mats'][i, :n].astype(np.float32), root=out['root_positions'][i, :n].astype(np.float32), joints=out['posed_joints'][i, :n].astype(np.float32), contacts=out['foot_contacts'][i, :n], **{k: v for k, v in (keyed(j, s) if j.get('keys') else {}).items() if k in ('face', 'marks')})
        print([f"{name}-{s}" for s, _, name, j in group], round(time.time()-t, 1), 's', flush=True)
