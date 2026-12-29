"""Over a wall, set by hand: crossing.py clips DIR | look OUT.png [name...]
The wall stands at z = 0, HIGH up and half DEEP to either side; he comes from +z and goes to -z. The point the game moves him with goes from
z = +HALF to -HALF at one speed while the crossing runs from 0 to 1. Boots and palms stand where they stand; his hips, trunk and the boots in the
air go through the positions below, which is where a loaded man's are."""
import sys, os
from author import *
from scipy.interpolate import CubicSpline, PchipInterpolator
HIGH, DEEP, HALF = 1.15, .228, .95
BALL, FRONT, ANKLE, HEEL = .036, .112, .095, .06

def line(keys, ends='natural'):
    """The smoothest line through values at times; ends says how fast it sets off and arrives."""
    t = sorted(keys); v = D([np.atleast_1d(keys[k]) for k in t], float)
    return CubicSpline(t, v, bc_type=ends)
def calm(keys):
    """The same without ever going past a value."""
    t = sorted(keys); return PchipInterpolator(t, D([np.atleast_1d(keys[k]) for k in t], float))
def rolled(x, z, pitch, yaw):
    """The ankle over a boot that stands with its ankle over (x, z) when flat and has rolled over heel (toes up) or ball (heel up); degrees."""
    p, a = np.radians(pitch), np.radians(-yaw); ahead = D([-np.sin(a), 0, -np.cos(a)]); up = D([0, 1., 0]); r, h = (-HEEL, 0) if pitch >= 0 else (FRONT, BALL)
    v = ahead*np.cos(p)+up*np.sin(p); u = up*np.cos(p)-ahead*np.sin(p); return D([x, 0, z])+ahead*r+up*h+u*(ANKLE-h)-v*r

class Boot:
    """Stands: (from, to, x, z, yaw, {time: pitch}). Between two of them it goes through the points given in air: {time: (x, y, z)}, pitch and yaw by their own lines."""
    def __init__(s, stands, air, pitch, yaw):
        s.stands, s.pitch, s.yaw, s.fly = stands, calm(pitch), calm(yaw), []
        for a, b in zip(stands, stands[1:]):
            t0, t1 = a[1], b[0]; go = lambda t, st: rolled(st[2], st[3], float(s.pitch(t)[0]), st[4]); e = 1e-3
            keys = {t0: go(t0, a), t1: go(t1, b), **{t: v for t, v in air.items() if t0 < t < t1}}
            s.fly.append((t0, t1, line(keys, ((1, (go(t0, a)-go(t0-e, a))/e), (1, D([0, -1.1, 0.]))))))
        first, last = stands[0], stands[-1]; s.before = {t: v for t, v in air.items() if t < first[0]}; s.after = {t: v for t, v in air.items() if t > last[1]}
        go = lambda t, st: rolled(st[2], st[3], float(s.pitch(t)[0]), st[4])
        if s.before: s.fly.append((-9, first[0], line({**s.before, first[0]: go(first[0], first)}, ('natural', (1, D([0, -1.1, 0.]))))))
        if s.after: s.fly.append((last[1], 9, line({last[1]: go(last[1], last), **s.after}, ((1, (go(last[1], last)-go(last[1]-1e-3, last))/1e-3), 'natural'))))
    def at(s, t):
        """Ankle, (toes up, to his left) and which of heel and ball stand."""
        p = float(s.pitch(t)[0]); y = float(s.yaw(t)[0])
        for a, b, x, z, w in s.stands:
            if a <= t <= b: return rolled(x, z, p, w), (p, w), (p > -8, p < 8)
        for a, b, f in s.fly:
            if a <= t <= b: return f(t), (p, y), (False, False)
        raise ValueError(t)

def sweep(k, t):
    """Everything at one moment as a key for body()."""
    v = lambda n: k[n](t); hips = v('hips'); L, R = k['L'].at(t), k['R'].at(t); q = dict(hips=hips, pelvis=tuple(v('pelvis')), trunk=tuple(v('trunk')), look=v('look'), footL=(L[0], L[1]), footR=(R[0], R[1]), kneeL=v('kneeL'), kneeR=v('kneeR'),
        handL=(v('palmL'), None), handR=(v('palmR'), None), elbowL=v('elbowL') if 'elbowL' in k else D([.6, -.55, .5]), elbowR=v('elbowR') if 'elbowR' in k else D([-.6, -.75, .3])); return q, (*L[2], *R[2])

def over(name, r):
    """One way over the wall as lines through time (s), u = 1 at span."""
    j = lambda a: r.uniform(-a, a); make, flip = WAYS[name]; return dict(make(j), flip=flip)

def side(j):
    """Left palm down, both legs swung over beside it to the right, trunk leaning over the straight arm."""
    T = 1.2; h = j(.03)
    k = dict(span=T, palms=dict(L=(.18, .66)))
    k['hips'] = line({-.2: (.0, .93, 1.31), -.1: (.01, .90, 1.12), 0: (.015, .865, .93), .07: (.02, .845, .80), .13: (.015, .885, .69), .2: (-.005, .985, .57), .3: (-.04, 1.185+h, .42), .4: (-.07, 1.33+h, .275), .5: (-.085, 1.395+h, .135), .6: (-.08, 1.38+h, -.015), .7: (-.055, 1.28+h*.5, -.18), .8: (-.03, 1.11, -.345), .9: (-.01, .925, -.51), 1.0: (.0, .825, -.68), 1.06: (.0, .81, -.78), 1.14: (.0, .845, -.93), 1.24: (.0, .875, -1.12), 1.36: (.0, .89, -1.36), 1.5: (.0, .885, -1.66)})
    k['trunk'] = line({-.2: (26, -4, 0), 0: (30, -12, 3), .15: (38, -16, 12), .3: (43, -4, 28), .45: (42, 8, 36), .6: (33, 10, 27), .75: (22, 4, 10), .9: (24, -2, 0), 1.02: (31, -4, -3), 1.2: (27, 4, 0), 1.35: (24, 0, 0), 1.5: (24, -4, 0)})
    k['pelvis'] = line({-.2: (14, 6, 0), 0: (14, 4, 0), .15: (12, -4, 6), .3: (6, 0, 27), .45: (4, 10, 40), .6: (6, 14, 30), .75: (8, 8, 10), .9: (12, 2, 0), 1.02: (18, -4, 0), 1.2: (14, 4, 0), 1.35: (13, 0, 0), 1.5: (13, -5, 0)})
    k['look'] = calm({-.2: (.1, .9, -1.2), 0: (.12, .95, -.4), .2: (.1, .5, -1.4), .5: (0, .1, -1.6), .8: (0, .1, -2.1), 1.0: (0, .7, -4.5), 1.2: (0, 1.3, -7), 1.5: (0, 1.3, -8)})
    k['L'] = Boot([(-.08, .20, .10, .74, 0), (1.12, 1.33, .09, -1.27, 0)], {-.2: (.09, .36, 1.12), .24: (.085, .245, .60), .31: (.02, .53, .70), .4: (-.13, .95, .55), .48: (-.26, 1.25, .37), .56: (-.34, 1.375, .13), .65: (-.32, 1.36, -.14), .73: (-.22, 1.22, -.37), .81: (-.09, .95, -.53), .9: (.02, .63, -.67), 1.0: (.09, .37, -.91), 1.07: (.10, .20, -1.15), 1.42: (.08, .34, -1.17), 1.5: (.07, .42, -1.35)},
        {-.2: -10, -.08: 6, 0: 0, .06: -4, .12: -30, .2: -72, .3: -55, .45: -25, .6: -12, .8: -18, 1.0: 4, 1.12: 8, 1.17: 0, 1.24: -8, 1.33: -52, 1.5: -60}, {-.2: 0, .2: 0, .45: -35, .65: -28, .9: -4, 1.5: 0})
    k['R'] = Boot([(.90, 1.16, -.11, -.70, -6)], {-.2: (-.09, .30, 1.72), -.1: (-.10, .50, 1.42), 0: (-.12, .51, 1.06), .08: (-.18, .50, .80), .16: (-.36, .74, .57), .23: (-.50, 1.10, .37), .31: (-.58, 1.37, .15), .4: (-.60, 1.42, -.10), .49: (-.53, 1.335, -.36), .58: (-.35, 1.11, -.545), .68: (-.24, .76, -.66), .79: (-.15, .39, -.715), 1.24: (-.10, .32, -.72), 1.34: (-.10, .50, -1.0), 1.42: (-.10, .48, -1.45), 1.5: (-.10, .36, -1.85)},
        {-.2: -68, -.1: -60, 0: -30, .1: -12, .25: 4, .4: 0, .6: -20, .8: -24, .9: -14, .95: 0, 1.03: -3, 1.1: -22, 1.16: -60, 1.24: -66, 1.4: 0, 1.5: 10}, {-.2: -6, .1: -12, .3: -48, .5: -38, .75: -10, .9: -6, 1.5: -4})
    k['kneeL'] = calm({-.2: (.12, .1, -1), .15: (.12, .1, -1), .35: (-.35, .55, -1), .55: (-.35, .75, -.9), .75: (-.1, .8, -.8), .95: (.1, .4, -1), 1.5: (.1, .15, -1)})
    k['kneeR'] = calm({-.2: (-.12, .1, -1), 0: (-.2, .4, -1), .2: (-.3, .9, -.6), .4: (-.1, 1, -.3), .6: (-.15, .9, -.7), .8: (-.15, .5, -1), 1.0: (-.15, .1, -1), 1.5: (-.12, .15, -1)})
    k['palmL'] = calm({-.2: (.26, 1.12, .82), -.05: (.27, 1.24, .60), .08: (.25, 1.27, .27), .18: (.24, HIGH, .108), .66: (.24, HIGH, .108), .76: (.31, 1.24, -.16), .9: (.27, 1.12, -.75), 1.1: (.16, 1.08, -1.2), 1.5: (.16, 1.08, -1.95)})
    k['palmR'] = lambda t: shoulder(k, t, 'R')
    return k

def seat(j):
    """Left palm down, he sits over: his right hip slides across the top, the right leg goes first and the left one is drawn after it."""
    T = 1.2; h = j(.012)
    k = dict(span=T, palms=dict(L=(.18, .64)))
    k['hips'] = line({-.2: (.0, .93, 1.31), -.1: (.0, .90, 1.12), 0: (-.005, .865, .93), .07: (-.01, .845, .80), .13: (-.02, .885, .69), .2: (-.03, .985, .565), .29: (-.045, 1.16+h, .42), .37: (-.05, 1.27+h, .30), .45: (-.05, 1.30+h, .185), .55: (-.045, 1.295+h, .045), .64: (-.04, 1.27+h, -.10), .73: (-.025, 1.17, -.25), .81: (-.01, 1.03, -.375), .89: (.0, .895, -.50), .98: (.0, .81, -.645), 1.05: (.0, .80, -.765), 1.14: (.0, .84, -.93), 1.24: (.0, .875, -1.12), 1.36: (.0, .89, -1.36), 1.5: (.0, .885, -1.66)})
    k['trunk'] = line({-.2: (26, -4, 0), 0: (29, -12, 2), .15: (35, -14, 8), .3: (30, -2, 15), .45: (20, 8, 17), .6: (16, 10, 12), .73: (22, 5, 5), .87: (32, -2, 0), 1.0: (38, -4, -3), 1.2: (29, 4, 0), 1.35: (24, 0, 0), 1.5: (24, -4, 0)})
    k['pelvis'] = line({-.2: (14, 6, 0), 0: (14, 4, 0), .15: (8, 4, 4), .3: (-4, 18, 10), .45: (-14, 32, 12), .6: (-12, 28, 6), .75: (2, 12, 0), .9: (14, 2, 0), 1.02: (20, -4, 0), 1.2: (15, 4, 0), 1.35: (13, 0, 0), 1.5: (13, -5, 0)})
    k['look'] = calm({-.2: (.1, .9, -1.2), 0: (.12, .95, -.4), .2: (.1, .6, -1.4), .45: (-.1, .1, -1.5), .8: (0, 0, -1.9), 1.0: (0, .7, -4.5), 1.2: (0, 1.3, -7), 1.5: (0, 1.3, -8)})
    k['L'] = Boot([(-.08, .20, .10, .74, 0), (1.12, 1.33, .09, -1.25, 0)], {-.2: (.09, .36, 1.12), .24: (.10, .245, .60), .31: (.11, .44, .74), .4: (.11, .70, .70), .49: (.08, 1.0, .58), .57: (.03, 1.265, .42), .645: (-.02, 1.375, .165), .72: (-.03, 1.345, -.12), .79: (-.01, 1.17, -.37), .87: (.03, .85, -.55), .95: (.07, .55, -.73), 1.04: (.10, .28, -1.0), 1.42: (.08, .34, -1.17), 1.5: (.07, .42, -1.35)},
        {-.2: -10, -.08: 6, 0: 0, .06: -4, .12: -30, .2: -72, .3: -60, .45: -35, .6: -2, .75: -6, .9: -14, 1.0: 4, 1.12: 8, 1.17: 0, 1.24: -8, 1.33: -52, 1.5: -60}, {-.2: 0, .2: 0, .5: 6, .7: 10, .9: 2, 1.5: 0})
    k['R'] = Boot([(.88, 1.14, -.12, -.66, -8)], {-.2: (-.09, .30, 1.72), -.1: (-.10, .50, 1.42), 0: (-.12, .51, 1.06), .08: (-.14, .52, .76), .16: (-.17, .80, .50), .23: (-.17, 1.17, .30), .3: (-.15, 1.385, .06), .38: (-.13, 1.375, -.21), .46: (-.14, 1.22, -.41), .55: (-.15, .99, -.535), .66: (-.15, .70, -.60), .78: (-.13, .36, -.645), 1.24: (-.10, .32, -.72), 1.34: (-.10, .50, -1.0), 1.42: (-.10, .48, -1.45), 1.5: (-.10, .36, -1.85)},
        {-.2: -68, -.1: -60, 0: -30, .1: -8, .22: 16, .35: 14, .5: -4, .7: -22, .88: -14, .93: 0, 1.01: -3, 1.08: -22, 1.14: -60, 1.24: -66, 1.4: 0, 1.5: 10}, {-.2: -6, .1: -4, .3: 6, .5: 8, .75: -4, .88: -8, 1.5: -4})
    k['kneeL'] = calm({-.2: (.12, .1, -1), .15: (.12, .1, -1), .35: (.25, .25, -1), .55: (.35, .7, -.8), .7: (.25, 1, -.4), .85: (.15, .7, -.8), 1.0: (.1, .3, -1), 1.5: (.1, .15, -1)})
    k['kneeR'] = calm({-.2: (-.12, .1, -1), 0: (-.15, .4, -1), .15: (-.25, .9, -.6), .3: (-.25, 1, -.2), .45: (-.2, 1, -.4), .65: (-.15, .6, -1), 1.0: (-.15, .1, -1), 1.5: (-.12, .15, -1)})
    k['palmL'] = calm({-.2: (.26, 1.12, .82), -.05: (.27, 1.24, .60), .08: (.25, 1.27, .27), .18: (.24, HIGH, .108), .64: (.24, HIGH, .108), .74: (.33, 1.22, -.12), .9: (.27, 1.10, -.75), 1.1: (.16, 1.05, -1.2), 1.5: (.16, 1.08, -1.95)})
    k['palmR'] = lambda t: shoulder(k, t, 'R')
    return k

def loaded(j):
    """Under a load, both palms down: his right knee goes up on the top outside them. On that knee and the right hand he swings the left leg round over the wall, lets himself down on it, deep into the knee, and draws the right one after."""
    T = 2.0; h = j(.015)
    k = dict(span=T, palms=dict(L=(.28, 1.04), R=(.28, 1.20)))
    k['hips'] = line({-.2: (.0, .925, 1.12), 0: (.0, .90, .94), .2: (.01, .90, .76), .35: (.015, .905, .63), .5: (.0, .965, .52), .65: (-.03, 1.09, .41), .8: (-.06, 1.24+h, .29), .95: (-.08, 1.33+h, .165), 1.05: (-.085, 1.345+h, .06), 1.15: (-.075, 1.335+h, -.05), 1.28: (-.04, 1.225, -.20), 1.4: (.0, 1.05, -.345), 1.5: (.02, .895, -.455), 1.6: (.02, .765, -.55), 1.7: (.015, .695, -.645), 1.82: (.0, .69, -.76), 1.95: (.0, .765, -.885), 2.1: (.0, .85, -1.04), 2.3: (.0, .885, -1.23)})
    k['trunk'] = line({-.2: (22, -3, 0), 0: (27, -4, 0), .2: (29, 0, 0), .45: (30, 0, -3), .65: (42, -4, -7), .8: (54, -8, -12), 1.0: (62, -12, -16), 1.15: (58, -10, -14), 1.3: (42, 0, -7), 1.5: (33, 6, -1), 1.7: (43, 0, 0), 1.9: (38, -4, 0), 2.1: (29, -4, 0), 2.3: (25, 0, 0)})
    k['pelvis'] = line({-.2: (12, 5, 0), 0: (13, 0, 0), .2: (14, -4, 0), .45: (14, -8, 6), .65: (24, -2, 4), .8: (36, 6, -6), 1.0: (44, 2, -16), 1.15: (36, -10, -15), 1.3: (24, -10, -4), 1.5: (16, 4, 0), 1.7: (24, 0, 0), 1.9: (20, -6, 0), 2.1: (15, -4, 0), 2.3: (13, 2, 0)})
    k['look'] = calm({-.2: (0, .9, -1), .2: (0, 1.0, -.6), .6: (0, .9, -1.2), 1.0: (.1, .1, -1.5), 1.4: (.1, .1, -1.6), 1.7: (0, .7, -4.5), 2.0: (0, 1.3, -7), 2.3: (0, 1.3, -8)})
    k['L'] = Boot([(-.10, .64, .10, .62, 0), (1.50, 1.98, .10, -.68, 4)], {-.2: (.10, .17, .80), .74: (.13, .32, .62), .85: (.29, .68, .60), .95: (.47, 1.03, .48), 1.04: (.59, 1.27, .26), 1.12: (.61, 1.34, .02), 1.20: (.53, 1.25, -.24), 1.30: (.34, .90, -.48), 1.40: (.18, .47, -.63), 2.1: (.09, .32, -.82), 2.3: (.08, .24, -1.30)},
        {-.2: 14, -.10: 8, 0: 0, .35: -3, .5: -26, .64: -66, .85: -58, 1.0: -34, 1.12: -14, 1.3: -18, 1.44: 2, 1.5: 6, 1.56: 0, 1.75: -4, 1.86: -22, 1.98: -58, 2.1: -60, 2.3: 6}, {-.2: 0, .64: 0, .9: 26, 1.08: 34, 1.3: 14, 1.5: 4, 2.3: 0})
    k['R'] = Boot([(-.6, .12, -.11, 1.0, -4), (1.86, 2.4, -.13, -1.02, -8)], {.25: (-.17, .42, .88), .38: (-.32, .80, .74), .50: (-.40, 1.09, .64), .62: (-.42, 1.225, .54), .75: (-.42, 1.235, .48), 1.0: (-.41, 1.235, .44), 1.15: (-.41, 1.25, .39), 1.29: (-.41, 1.35, .22), 1.41: (-.39, 1.385, -.06), 1.52: (-.33, 1.22, -.34), 1.64: (-.24, .80, -.64), 1.75: (-.17, .38, -.88)},
        {-.2: -16, 0: -34, .12: -58, .3: -40, .5: -55, .7: -80, 1.05: -80, 1.25: -55, 1.45: -22, 1.7: -20, 1.8: 2, 1.86: 6, 1.92: 0, 2.15: -4, 2.3: -18}, {-.2: -4, .4: -10, .7: 8, 1.1: 8, 1.4: -30, 1.7: -14, 1.86: -8, 2.3: -8})
    k['kneeL'] = calm({-.2: (.12, .1, -1), .62: (.12, .1, -1), .82: (.7, .3, -1), 1.0: (.9, .7, -.7), 1.15: (.7, 1, -.6), 1.3: (.4, .8, -.8), 1.46: (.15, .3, -1), 2.3: (.1, .15, -1)})
    k['kneeR'] = calm({-.2: (-.12, .1, -1), .15: (-.15, .2, -1), .32: (-.5, .6, -.9), .55: (-.4, .3, -1), .8: (-.3, -.1, -1), 1.1: (-.35, -.1, -1), 1.3: (-.8, .3, -.8), 1.45: (-.7, .8, -.5), 1.62: (-.35, .8, -.8), 1.86: (-.15, .3, -1), 2.3: (-.12, .15, -1)})
    for s, m in (('L', 1), ('R', -1)):
        off = k['palms'][s][1]; k['palm'+s] = calm({-.2: (.20*m, 1.10, .72), 0: (.23*m, 1.25, .52), .16: (.25*m, 1.29, .27), .28: (.24*m, HIGH, .108), off: (.24*m, HIGH, .108), off+.13: (.27*m, 1.32, -.16), off+.30: (.25*m, 1.20, -.52), 1.7: (.20*m, .86, -.98), 2.0: (.18*m, 1.02, -1.25), 2.3: (.17*m, 1.08, -1.56)})
    out = calm({-.2: (.6, -.5, .5), .1: (.8, -.2, .4), .28: (1, .35, .2), .7: (1, .2, .3), 1.0: (.8, 0, .6), 1.3: (.6, -.5, .5), 2.3: (.6, -.55, .5)}); k['elbowL'], k['elbowR'] = out, (lambda t: out(t)*[-1, 1, 1]); return k

def shoulder(k, t, s):
    """The hand that keeps the rifle, outside its shoulder and a little ahead of it, where the game carries it."""
    side = 1 if s == 'L' else -1; h = k['hips'](t); lean, twist, tilt = k['trunk'](t); up = qrot(euler(lean, twist, tilt), D([.17*side, .46, 0])); return h+up+D([.10*side, -.16, -.20])

def frames(k, lead=.2, tail=.3):
    """The whole take at 30 pictures a second, u = 0 on picture lead * 30."""
    n = int(round((lead+k['span']+tail)*FPS)); out = [sweep(k, i/FPS-lead) for i in range(n)]; keys, held = [o[0] for o in out], D([o[1] for o in out]); t = np.arange(n)/FPS-lead
    palms = np.stack([(t >= k['palms'][s][0]-1e-6) & (t < k['palms'][s][1]-1e-6) if s in k['palms'] else t < -9 for s in 'LR'], -1)
    keys, moved = relax(keys, held, palms); print('moved cm: hips %.0f boots %.0f %.0f' % tuple(100*np.linalg.norm(moved[:, i:i+3], axis=-1).max() for i in (0, 3, 6)))
    return ([mirrored(q) for q in keys], held[:, [2, 3, 0, 1]], palms[:, ::-1]) if k.get('flip') else (keys, held, palms)
def way_of(k, n, lead=.2):
    """The point the game moves him with. Before and after it goes at the speed he has there."""
    t = np.arange(n)/FPS-lead; u = t/k['span']; z = HALF-2*HALF*u; return np.stack([0*z, z, 0*z], -1)
def taken(k, lead=.2):
    ks, held, palms = frames(k, lead); P, Q = zip(*[body(x) for x in ks]); P, Q = D(P), D(Q); Q = continuous(Q); local = np.zeros((len(P), 37, 7)); local[..., :3] = rig.offset; local[:, 0, :3] = P[:, 0]
    for i, a in enumerate(rig.parents): local[:, i, 3:] = Q[:, i] if a < 0 else qmul(qinv(Q[:, a]), Q[:, i])
    return local, held, palms, way_of(k, len(P), lead), P, Q, ks
def deep(v, r):
    """How far a ball of radius r round v reaches into the wall, m; negative outside it."""
    y, z = v[..., 1]-HIGH, np.abs(v[..., 2])-DEEP; return r-np.where((y < 0) & (z < 0), np.maximum(y, z), np.hypot(np.maximum(y, 0), np.maximum(z, 0)))
BOOT = D([[0, -.055, .05], [0, -.055, -.05], [0, -.05, -.14]])
def reaches(hip, foot, pole, phi):
    """The knee between hip and ankle, on the side of pole and then turned by phi round the line between them."""
    v = foot-hip; d = np.linalg.norm(v, axis=-1); n = v/d[:, None]; e = np.minimum(d, .8549); along = (rig.leg**2-rig.shin**2+e*e)/(2*e); off = np.sqrt(np.maximum(rig.leg**2-along**2, 1e-9)); u = unit(pole-n*(pole*n).sum(-1, keepdims=True)); w = np.cross(n, u); return hip+n*along[:, None]+(u*np.cos(phi)[:, None]+w*np.sin(phi)[:, None])*off[:, None], d
def wound(pelvis, hip, knee, foot):
    """How far the thigh is turned about its own length from where it would hang or lift with the kneecap ahead: out of the hip this goes a third of a turn in all, no further."""
    t = qrot(qinv(pelvis), unit(knee-hip)); x = qrot(qinv(pelvis), unit(np.cross(foot-knee, knee-hip))); c = t[:, 0]/np.maximum(1-t[:, 1], .05)
    ref = np.stack([1-t[:, 0]*c, t[:, 0], -t[:, 2]*c], -1); return np.arctan2((np.cross(ref, x)*t).sum(-1), (ref*x).sum(-1))
def relax(ks, held, palms):
    """Hand-set lines say what he does; this keeps his limbs their length, his legs out of the wall, out of each other and out of the arm he leans on. It moves hips and flying boots as little and as smoothly as that takes."""
    from scipy.optimize import least_squares; from scipy.sparse import lil_matrix
    P, Q = map(D, zip(*[body(x) for x in ks])); n = len(ks); H = P[:, 0]; own = {b: P[:, I[b]]-H for b in ('LegL', 'LegR', 'ArmL', 'ArmR', 'Spine', 'Chest', 'Neck', 'Head')}; own['pack'] = own['Chest']+qrot(Q[:, I['Chest']], D([0, -.02, .24])); own['plate'] = own['Chest']+qrot(Q[:, I['Chest']], D([0, -.05, -.06]))
    foot = {s: D([x['foot'+s][0] for x in ks]) for s in 'LR'}; pole = {s: D([x['knee'+s] for x in ks], float) for s in 'LR'}; palm = {s: D([x['hand'+s][0] for x in ks]) for s in 'LR'}; boot = {s: qrot(D([euler(-x['foot'+s][1][0], x['foot'+s][1][1], 0) for x in ks])[:, None], BOOT[None]) for s in 'LR'}; stands = dict(L=held[:, :2].any(1), R=held[:, 2:].any(1)); w = np.linspace(0, 1, 7)[:, None, None]; pos = lambda v: np.maximum(v, 0)
    def parts(x):
        x = x.reshape(n, 11); h = H+x[:, :3]; out = [x[:, :3]*.8, x[:, 3:9]*.5, x[:, 9:]*.06]; leg = {}
        for k, s in enumerate('LR'):
            a = foot[s]+x[:, 3+3*k:6+3*k]; hip = h+own['Leg'+s]; knee, d = reaches(hip, a, pole[s], x[:, 9+k]); by = wound(Q[:, 0], hip, knee, a); out += [pos(np.abs(by)-.7)*2.5]; thigh, shin = hip*(1-w)+knee*w, knee*(1-w)+a*w; leg[s] = np.concatenate([thigh, shin[1:]]); out += [pos(d-.848)*40, pos(.33-d)*14, x[:, 3+3*k:6+3*k]*np.where(stands[s], 200, 0)[:, None]]
            out += [pos(deep(thigh[1:], .085-.012*w[1:, :, 0])+.012).T*22, pos(deep(shin, .066)+.012).T*22, pos(deep(a[:, None]+boot[s], .042)+.03)*22]
            if palms[:, k].any():
                top = h+own['Arm'+s]; out += [pos(np.linalg.norm(palm[s]-top, axis=-1)-.665)*np.where(palms[:, k], 30, 0)]
        gap = lambda A, B, r: pos(r-np.linalg.norm(A[:, None]-B[None], axis=-1)).max((0, 1)); out += [gap(leg['L'][3:], leg['R'][3:], .135)*14]
        for k, s in enumerate('LR'):
            if palms[:, k].any(): arm = (h+own['Arm'+s])*(1-w)+palm[s]*w; out += [gap(leg[t][2:], arm[1:], .125)*np.where(palms[:, k], 14, 0) for t in 'LR']
        for b, r in (('Spine', .15), ('pack', .15), ('plate', .15), ('Head', .13)): out += [pos(deep(h+own[b], r)+.01)*22]
        out += [pos(deep(h, .16)+.01)*22]; return [o.reshape(n, -1) for o in out]
    m = sum(o.shape[1] for o in parts(np.zeros(n*11))); second = lambda x: (x[2:]-2*x[1:-1]+x[:-2])*D([26.]*3+[13]*6+[.8]*2)
    fun = lambda x: np.concatenate([np.concatenate(parts(x), 1).reshape(-1), second(x.reshape(n, 11)).reshape(-1)]); S = lil_matrix((n*m+(n-2)*11, n*11), dtype=int)
    for i in range(n): S[i*m:(i+1)*m, i*11:(i+1)*11] = 1
    for i in range(n-2):
        for j in range(11): S[n*m+i*11+j, [(i+q)*11+j for q in range(3)]] = 1
    x = least_squares(fun, np.zeros(n*11), jac_sparsity=S, max_nfev=60, x_scale=np.tile([.1]*9+[.6]*2, n)).x.reshape(n, 11)
    for i, k in enumerate(ks):
        k['hips'], k['hinged'] = H[i]+x[i, :3], True   # his knees fold the way these say, whichever way the thigh points
        for j, s in enumerate('LR'):
            a = foot[s][i]+x[i, 3+3*j:6+3*j]; hip = k['hips']+own['Leg'+s][i]; knee, _ = reaches(hip[None], a[None], pole[s][i][None], x[i, 9+j][None]); k['foot'+s] = (a, k['foot'+s][1]); k['knee'+s] = unit(knee[0]-(hip+a)/2)
    return ks, x
def off_reach(k, P, Q, ks):
    """Where a boot is further off than his leg reaches, or nearer than his knee folds, cm."""
    out = []
    for n, x in enumerate(ks):
        for s in 'LR': d = np.linalg.norm(D(x['foot'+s][0])-P[n, I['Leg'+s]]); out += [((d-.855)*100, n, 'leg'+s+' far'), ((.30-d)*100, n, 'leg'+s+' folded')]
    for s in 'LR': by = np.degrees(np.abs(wound(Q[:, 0], P[:, I['Leg'+s]], P[:, I['Shin'+s]], P[:, I['Foot'+s]]))); n = int(by.argmax()); out.append((by[n]-55, n, f'thigh{s} wound {by[n]:.0f} deg'))
    return [f'{d:.1f} {w} at {n}' for d, n, w in sorted(out, reverse=True)[:5] if d > 0]
SOLID = [('LegL', 'ShinL', .085, .07), ('LegR', 'ShinR', .085, .07), ('ShinL', 'FootL', .065, .06), ('ShinR', 'FootR', .065, .06), ('FootL', 'ToeL', .06, .045), ('FootR', 'ToeR', .06, .045), ('Hips', 'Spine', .14, .14), ('Spine', 'Chest', .15, .16), ('Neck', 'Head', .1, .13), ('ArmR', 'ForearmR', .06, .05), ('ForearmR', 'HandR', .045, .045)]
def inside(P, Q):
    """How deep each part of him goes into the wall at worst, cm, and when."""
    out = []
    for a, b, r0, r1 in SOLID:
        w = np.linspace(0, 1, 9)[:, None, None]; d = deep(P[None, :, I[a]]*(1-w)+P[None, :, I[b]]*w, r0+(r1-r0)*w[..., 0]).max(0); out.append((d.max()*100, int(d.argmax()), a))
    d = deep(P[:, I['Chest']]+qrot(Q[:, I['Chest']], D([0, -.02, .24])), .15); out.append((d.max()*100, int(d.argmax()), 'pack')); return [f'{d:.0f} cm {w} at {n}' for d, n, w in sorted(out, reverse=True) if d > 1][:6]
def mirrored(q):
    """The same moment with left and right changed over."""
    other = dict(L='R', R='L'); m = D([-1., 1, 1]); t = lambda v: tuple(D(v, float)*[1, -1, -1]); out = dict(hinged=True, hips=q['hips']*m, pelvis=t(q['pelvis']), trunk=t(q['trunk']), look=D(q['look'])*m)
    for s, o in other.items(): (a, (up, yaw)), (palm, _) = q['foot'+s], q['hand'+s]; out['foot'+o], out['hand'+o], out['knee'+o], out['elbow'+o] = (D(a)*m, (up, -yaw)), (D(palm)*m, None), D(q['knee'+s])*m, D(q['elbow'+s])*m
    return out

WAYS = {'over_left-0': (side, False), 'over_left-1': (seat, False), 'over_right-0': (side, True), 'over_right-1': (seat, True), 'over_both-0': (loaded, False), 'over_both-1': (loaded, True)}
def clips(folder, lead=.2):
    """What bake.py reads: the pose, the boots and palms that bear him, the way under him, and where the crossing starts, the first palm lands, the last one leaves and the crossing ends."""
    os.makedirs(folder, exist_ok=True)
    for n, name in enumerate(WAYS):
        k = over(name, np.random.default_rng(100+n)); local, held, palms, way, P, Q, ks = taken(k); on = np.flatnonzero(palms.any(1)); a = int(round(lead*FPS)); np.savez(f'{folder}/{name}.npz', pose=local, held=held, palms=palms, way=way, over=D([a, on[0], on[-1]+1, a+int(round(k['span']*FPS))]))
        print(name, 'reach', off_reach(k, P, Q, ks) or 'fine', 'wall', inside(P, Q) or 'clear')
def draw(name, seed=0, W=230, H=250, every=.1):
    from PIL import Image, ImageDraw
    k = over(name, np.random.default_rng(seed)); local, held, palms, way, P, Q, ks = taken(k); print(name, 'reach', off_reach(k, P, Q, ks) or 'fine', 'wall', inside(P, Q) or 'clear')
    ts = np.arange(-.1, k['span']+.25, every); im = Image.new('RGB', (W*len(ts), H*3), (238, 237, 232)); d = ImageDraw.Draw(im); S = 118
    for n, t in enumerate(ts):
        f = int(round((t+.2)*FPS)); p = P[min(f, len(P)-1)]
        for row, (ax, sx) in enumerate(((2, 1), (0, 1), (None, 1))):
            ox, oy = n*W+W//2, (row+1)*H-22
            if ax is None: see = lambda v: (ox-v[0]*S, (row+1)*H-H//2-0+v[2]*S*.95-10)       # from above, going up the picture
            else: see = (lambda v: (ox+(v[2])*S*-1*-1 if False else ox-(v[2])*S, oy-v[1]*S)) if ax == 2 else (lambda v: (ox+v[0]*S*-1, oy-v[1]*S))
            if ax == 2: x0, y0 = see(D([0, HIGH, DEEP])); x1, y1 = see(D([0, 0, -DEEP])); d.rectangle([min(x0, x1), y0, max(x0, x1), y1], fill=(205, 196, 170))
            elif ax == 0: x0, y0 = see(D([.95, HIGH, 0])); x1, y1 = see(D([-.95, 0, 0])); d.rectangle([min(x0, x1), y0, max(x0, x1), y1], fill=(205, 196, 170))
            else: x0, y0 = see(D([.95, 0, DEEP])); x1, y1 = see(D([-.95, 0, -DEEP])); d.rectangle([min(x0, x1), min(y0, y1), max(x0, x1), max(y0, y1)], fill=(205, 196, 170))
            if ax is not None: d.line([n*W, oy, (n+1)*W, oy], fill=(150, 150, 150))
            for chain, col, wd in ((('Hips', 'Spine', 'Chest', 'Neck', 'Head'), (60, 60, 60), 7), (('Chest', 'ClavicleL', 'ArmL', 'ForearmL', 'HandL'), (20, 110, 190), 5), (('Chest', 'ClavicleR', 'ArmR', 'ForearmR', 'HandR'), (200, 80, 40), 5), (('Hips', 'LegL', 'ShinL', 'FootL', 'ToeL'), (20, 110, 190), 6), (('Hips', 'LegR', 'ShinR', 'FootR', 'ToeR'), (200, 80, 40), 6)):
                q = [see(p[I[b]]) for b in chain]; d.line([c for v in q for c in v], fill=col, width=wd)
            hx, hy = see(p[I['Head']]+D([0, .06, 0])); d.ellipse([hx-13, hy-13, hx+13, hy+13], outline=(40, 40, 40), width=3)
            if row == 0: d.text((n*W+6, 6), f'{t:.2f}s u {t/k["span"]:.2f}', fill=(0, 0, 0))
        d.line([(n+1)*W, 0, (n+1)*W, 3*H], fill=(200, 200, 200))
    return im
if __name__ == '__main__':
    if sys.argv[1] == 'look':
        from PIL import Image
        ims = [draw(n) for n in (sys.argv[3:] or WAYS)]; w = max(i.width for i in ims); out = Image.new('RGB', (w, sum(i.height for i in ims))); y = 0
        for i in ims: out.paste(i, (0, y)); y += i.height
        out.save(sys.argv[2])
    if sys.argv[1] == 'clips': clips(sys.argv[2])
