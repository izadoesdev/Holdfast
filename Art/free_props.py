"""Free Towns shop miniatures. Solid painted silhouettes and sealed canvas parcels."""
from mesh import Model, Vector, rotation


def ribbon(m, sections, paint, edge, ends):
    # Each portrait section gives the horizontal position, bottom, crown and thickness.
    layers = [(x, hi-lo, d, min(hi-lo, d)*.23, -(hi+lo)/2, 0)
              for x, lo, hi, d in sections]
    colors = {}
    for i in range(len(layers)-1):
        color = ends.get(i, paint)
        for face in range(8):
            colors[i, face] = edge if face == 7 and i not in ends else color
    m.hull(layers, ends.get(0, paint), ends.get(len(layers)-2, paint),
           colors, rot=rotation(z=-90))


def seal(m, maker, x, y, z, size, ink):
    # A forked pennant, diamond, shield, kite or three hilltops.
    points = {
        "Vardan": [(-1, .8), (0, -.8), (1, .8)],
        "Meret": [(0, 1), (.9, 0), (0, -1), (-.9, 0), (0, 1)],
        "Orska": [(-.8, .7), (-.7, -.4), (0, -1), (.7, -.4), (.8, .7), (-.8, .7)],
        "Korven": [(-1, -.7), (-.2, .9), (1, .2), (-1, -.7)],
        "Taran": [(-1, -.5), (-.5, .5), (0, -.5), (.5, .5), (1, -.5)],
    }[maker]
    m.pipe((x, y, z+.15), (x, y, z-.22), size*1.4, "boot", cap="night", n=8)
    path = [(x+a*size, y+b*size, z-.26) for a, b in points]
    for a, b in zip(path, path[1:]):
        m.bar(a, b, size*.29, .16, ink)


def portrait(m):
    center = Vector([(min(axis)+max(axis))/2 for axis in zip(*m.verts)])
    for v in m.verts:
        v -= center
        v *= .01
    return m


def models():
    # Early curved timber backs give way to cropped, high-shouldered enamel shapes.
    for maker, edition, back, drop, reach, tail, body, trim in (
        ("Vardan", "47", 44, 14, 21, "log", "alloy", "rust"),
        ("Vardan", "58", 41, 11, 28, "wood", "coal", "gold1"),
        ("Vardan", "63", 36, 13, 24, "brick", "alloy", "frost"),
        ("Vardan", "81", 39, 9, 30, "field", "web", "ochre"),
        ("Vardan", "81S", 29, 8, 21, "field", "web", "red"),
        ("Vardan", "89", 34, 7, 33, "web", "olive", "sand"),
        ("Vardan", "04", 37, 6, 38, "coal", "badge", "band"),
        ("Vardan", "12", 32, 5, 36, "visor", "solar", "silver"),
        ("Meret", "Country", 48, 12, 25, "wood", "plank", "gold2"),
        ("Meret", "Woodsman", 43, 15, 33, "bark", "pine1", "rope"),
        ("Meret", "Highland", 46, 10, 39, "log", "rust", "straw"),
        ("Meret", "Ranger", 38, 9, 26, "pine1", "field", "yellow"),
        ("Meret", "Alpine", 41, 6, 36, "frost", "band", "cream"),
        ("Meret", "Twin", 44, 13, 17, "plank", "gold0", "gold2"),
        ("Meret", "12", 39, 11, 29, "rust", "coal", "silver"),
        ("Orska", "Patrol", 35, 11, 25, "boot", "solar", "yellow"),
        ("Orska", "Sentinel", 31, 6, 37, "night", "team", "cream"),
        ("Vardan", "72", 40, 12, 34, "plank", "field", "red"),
        ("Vardan", "96", 32, 8, 41, "cargo", "trim", "sand"),
        ("Vardan", "44", 46, 16, 29, "log", "bark", "ochre"),
        ("Korven", "K7", 36, 12, 35, "boot", "olive", "rust"),
        ("Korven", "K12", 33, 7, 43, "web", "armor", "hazard"),
        ("Korven", "Mammoth", 43, 14, 49, "trim", "cargo", "rope"),
        ("Korven", "Falcon", 29, 6, 32, "visor", "team", "silver"),
    ):
        m = Model("Free"+maker+edition)
        heavy = maker == "Korven" or edition in ("72", "96", "44")
        sport = maker == "Meret"
        end = reach + (35 if sport else 18)
        height = 10 if heavy else 6
        width = 12 if heavy else 8
        lip = 4 if edition in ("Twin", "12") and sport else 2
        ribbon(m, [
            (-back, -drop, 2, 6), (3-back, -drop-1, 3, 8),
            (-17, -5, 4 if drop > 9 else 6, 7), (-12, -4, height, width),
            (10, -height, height, width), (reach-4, -2, height-1, 7),
            (reach, 3-lip, 3+lip, 5), (end-2, 3-lip, 3+lip, 4),
            (end, 4-lip, 3+lip, 3),
        ], body, "steel", {0: "boot", 1: tail, 2: tail, 5: trim, 6: "coal", 7: "alloy"})
        if not sport:
            m.hull([(-17, 7, 5, 1, -13, 0), (-14, 6, 5, 1, -13, 0),
                    (0, 8, 6, 1, -8, 0)], tail, side={(0, 0): trim})
            depth = 23 if heavy else 15
            m.hull([(-depth, 13 if heavy else 7, 6, 1, 10, 0),
                    (-11, 12 if heavy else 7, 6, 1, 7, 0),
                    (0, 10, 6, 1, 5, 0)], "web", side={(0, 0): body})
        if heavy:
            m.hull([(8, 24, 8, 2, 1, 0), (14, 14, 6, 1, 4, 0)], tail, trim)
        seal(m, maker, -1, 0, -width/2, 2.1, trim)
        for x, y, length in [(-9, 2, 3), (7, -2, 2), (8, 1, 1)]:
            m.block((x, y, -width/2), (length, .35, .14), "zinc", rot=rotation(z=12))
        yield portrait(m)

    for edition, length, sweep, crown, finish, enamel in (
        ("Chief", 19, 8, 4, "wood", "alloy"),
        ("Compact", 12, 4, 5, "boot", "solar"),
        ("Service", 22, 5, 6, "web", "team"),
        ("Metro", 15, 3, 3, "night", "band"),
    ):
        m = Model("FreeOrska"+edition)
        ribbon(m, [(-11, -2, 2, 5), (-8, -4, crown, 7), (5, -4, crown, 7),
                   (length-2, -2, crown, 6), (length, -1, crown-1, 5)],
               enamel, "silver", {0: "coal", 3: "visor"})
        m.hull([(-16-sweep, 11, 6, 1, -4-sweep, 0), (-14-sweep, 10, 7, 1, -4-sweep, 0),
                (-6, 9, 7, 1, -6, 0), (0, 12, 6, 1, -4, 0)], finish,
               side={(0, 0): "steel"})
        seal(m, "Orska", -2, 0, -3.5, 1.6, "gold2")
        yield portrait(m)

    for maker, edition, cloth, binding, span, depth, crowns in (
        ("Vardan", "Pike", "canvas", "web", 74, 16, (7, 10, 9, 7, 5)),
        ("Vardan", "Lark", "bag", "bark", 46, 24, (9, 18, 21, 12, 8)),
        ("Vardan", "Ridge", "field", "rope", 63, 22, (12, 14, 24, 19, 11)),
        ("Taran", "Ash", "camo", "coal", 54, 19, (5, 11, 15, 17, 14)),
        ("Taran", "Oak", "cargo", "boot", 42, 34, (17, 24, 25, 24, 16)),
        ("Taran", "Bell", "canvas", "rust", 56, 28, (18, 22, 14, 11, 7)),
        ("Taran", "Thunder", "olive", "sand", 68, 32, (12, 24, 18, 26, 17)),
    ):
        m = Model("Free"+maker+edition)
        left, a, mid, b, right = crowns
        sections = [(-span, -5, left, depth*.68)]
        for x, h in ((-span*.56, a), (span*.56, b)):
            if x > 0:
                sections.append((0, -10, mid, depth))
            sections.extend([(x-5, -9, h, depth), (x-2, -8, h-1, depth*.94),
                             (x+2, -8, h-1, depth*.94), (x+5, -9, h, depth)])
        sections.append((span, -5, right, depth*.68))
        ribbon(m, sections, cloth, "bag", {2: binding, 7: binding})
        seal(m, maker, 0, (mid-10)/2, -depth/2, 4, "straw")
        yield portrait(m)
