"""Kowloon service lanes and mid-distance walk-ups, in the stage's Y-up metres."""

from random import Random

from wide_streets import surface


def _surface(kit, label, bounds, y, material):
    surface(kit, f"Kowloon depth/{label}", *bounds, y, material)


def _lane(kit, label, start, stop, low, high, along_x, asphalt, footway, edge, patch,
          crossings=(), low_side_entrances=()):
    def bounds(lo, hi, a=start, b=stop):
        return (a, b, lo, hi) if along_x else (lo, hi, a, b)

    _surface(kit, label, bounds(low, high), .026, asphalt)
    for side, (lo, hi, line) in enumerate(((low - .62, low, low + .15), (high, high + .62, high - .15))):
        gaps = sorted((*crossings, *low_side_entrances)) if side == 0 else crossings
        spans = []
        cursor = start
        for entrance, exit in gaps:
            spans.append((cursor, entrance))
            cursor = exit
        spans.append((cursor, stop))
        for a, b in spans:
            x0, x1, z0, z1 = bounds(lo, hi, a, b)
            kit.box(f"Kowloon depth/{label} raised footway", ((x0 + x1) / 2, .054, (z0 + z1) / 2),
                    (x1 - x0, .138, z1 - z0), footway)
        for i in range(2, int(stop - start) - 1, 3):
            a = start + i
            if any(a < exit and a + .65 > entrance for entrance, exit in gaps):
                continue
            _surface(kit, f"{label} broken kerb line", bounds(line - .027, line + .027, a, a + .65), .028, edge)
    for i in range(3, int(stop - start) - 2, 8):
        a = start + i
        for lo in (low + .16, high - .34):
            _surface(kit, f"{label} drainage cover", bounds(lo, lo + .18, a, a + .49), .032, patch)
            for slot in range(4):
                cut = a + .065 + .104 * slot
                _surface(kit, f"{label} drainage slot", bounds(lo + .025, lo + .155, cut, cut + .022), .033, asphalt)


def _junction(kit, materials):
    asphalt, footway, edge, patch = (materials[key] for key in ("lane", "walk", "road_edge", "steel"))
    # An east-west service street connects the two alleys through real open junctions.
    side_lanes = (("West stair lane", -25.3, -21.1), ("East loading lane", 20.1, 24.7))
    loading = (1.33, 4.45)
    _lane(kit, "Rear service street", -38, 40, -23.9, -19.6, True, asphalt, footway, edge, patch,
          crossings=tuple((low - .62, high + .62) for _, low, high in side_lanes))
    for side, (name, low, high) in enumerate(side_lanes):
        entrance = ((loading[0] - .62, loading[1] + .62),) if side == 1 else ()
        _lane(kit, name + " south", -19.6, 14.8, low, high, False, asphalt, footway, edge, patch,
              low_side_entrances=entrance)
        _lane(kit, name + " north", -47, -23.9, low, high, False, asphalt, footway, edge, patch)
    _lane(kit, "Loading court access", 11.52, side_lanes[1][1], *loading, True, asphalt, footway, edge, patch)
    for x, z in ((12.21, 1.03), (18.57, 1.03), (12.42, 4.77)):
        kit.rod("Kowloon depth/Loading access bollard", (x, .112, z), (x, .63, z), .048, patch, sides=8)
        kit.rod("Kowloon depth/Loading bollard reflective band", (x, .52, z), (x, .58, z), .049, edge, sides=8)
    kit.box("Kowloon depth/Low delivery pallet", (14.38, .101, 5.59), (.84, .16, .62), materials["slab"])
    kit.box("Kowloon depth/Sealed workshop crate", (14.38, .33, 5.59), (.68, .30, .48), materials["shutter"], .019)
    _surface(kit, "Front market apron", (-12.6, 18.4, 8.35, 9.60), .029, footway)
    for x in (-10.3, -7.2, -4.1, -.4, 3.1, 6.7, 10.4, 14.2, 17.2):
        _surface(kit, "Front market linear drain", (x - .46, x + .46, 9.23, 9.38), .034, patch)
        for opening in range(5):
            u = x - .35 + .15 * opening
            _surface(kit, "Front market drain opening", (u, u + .035, 9.253, 9.357), .035, asphalt)


def _walkup(front, width, depth, floors, body, materials, seed, shop):
    rng = Random(seed)
    wall, steel, sill, dry, amber, cool = (materials[key] for key in ("streak", "steel", "slab", "glass", "warm", "cool"))
    step = 2.27
    base = 2.59
    roof = base + step * (floors - 1)
    half = width * .5
    front.span("Reinforced plaster envelope", -half, half, -.08, roof, -depth, 0, body)
    front.span("Recessed plinth", -half, half, 0, .30, -.025, .07, sill)
    if shop:
        front.span("Workshop shutter", -half + .40, -.22, .27, 1.95, 0, .071, materials["shutter"])
        for height in (.45, .70, .95, 1.20, 1.45, 1.70):
            front.span("Shutter slat", -half + .43, -.25, height, height + .04, .071, .093, steel)
        front.span("Frosted workshop transom", .18, half - .34, 1.19, 1.96, .002, .088, cool)
        front.span("Service door", .18, half - .34, .22, 1.18, .003, .07, dry)
        front.mesh("Folded sheet-metal awning", [(-half, 2.30, .04), (half, 2.30, .04),
                                                (half, 2.06, .73), (-half, 2.06, .73)],
                   [(3, 2, 1, 0)], materials["awning"])
        front.span("Awning folded lip", -half, half, 2.02, 2.07, .69, .75, steel)
        for u in (-half + .25, half - .25):
            front.rod("Awning hanger", (u, 2.35, .04), (u, 2.07, .70), .023, steel, 6)
    else:
        front.span("Recessed street entrance", -.57, .57, .17, 2.20, 0, .055, dry)
        front.box("Intercom", .73, 1.38, .09, .105, .22, .08, steel)
        for u in (-half + .81, half - .81):
            front.box("Stairwell glazing", u, 1.55, .043, .70, 1.02, .085, amber)

    bays = max(3, round(width / 1.50))
    for storey in range(floors - 1):
        floor = base + step * storey
        front.span("Cantilever slab edge", -half - .02, half + .02, floor, floor + .19, -.13, .24, sill)
        for bay in range(bays):
            u = (bay + .5) * width / bays - half
            y = floor + 1.25 + rng.uniform(-.12, .12)
            pane = rng.choice((dry, dry, dry, amber, cool))
            front.box("Painted patched window surround", u, y, .033, .98, 1.13, .086, wall)
            front.panel("Recessed residential glass", u, y, .083, .79, .92, pane)
            front.box("Steel window mullion", u, y, .096, .033, .94, .03, steel)
            front.box("Stained window sill", u, y - .52, .111, 1.04, .105, .24, sill)
            if rng.randrange(3) == 0:
                front.box("Window AC casing", u + .29, y - .36, .24, .36, .27, .43, materials["ac"])
                front.box("Window AC radiator grille", u + .29, y - .36, .463, .26, .165, .023, steel)
            if storey == 0 and bay in (0, bays - 1):
                front.box("Caged balcony floor", u, floor + .13, .35, 1.18, .14, .65, sill)
                for offset in (-.50, -.25, 0, .25, .50):
                    front.box("Balcony cage bars", u + offset, floor + .60, .66, .031, .90, .043, steel)
                front.box("Balcony handrail", u, floor + 1.04, .66, 1.10, .042, .06, steel)
    for u in (-half + .18, half - .22):
        front.rod("Exposed drain stack", (u, .35, .12), (u, roof + .10, .12), .038, steel, 7)
    front.span("Parapet coping", -half - .08, half + .08, roof, roof + .32, -depth - .10, .07, sill)
    front.span("Roof access headhouse", -half + .31, -half + 1.67, roof + .20, roof + 1.43,
               -depth + .48, -depth + 1.98, wall)
    front.rod("Rooftop service water tank", (half - 1.37, roof + .32, -depth * .61),
              (half - 1.37, roof + 1.55, -depth * .61), .46, materials["tank"], 14)
    front.rod("Rooftop television mast", (.30, roof + .12, -depth * .57), (.30, roof + 1.74, -depth * .57), .023, steel, 6)
    for y in (roof + 1.37, roof + 1.58):
        front.rod("Rooftop aerial", (-.14, y, -depth * .57), (.75, y, -depth * .57), .014, steel, 6)


def build(kit):
    from neighborhood import Facade

    materials = {
        "lane": kit.mat("Kowloon depth/wet, repaired asphalt", "#30353c", .76, kind=4),
        "walk": kit.mat("Kowloon depth/mottled pavement", "#56535a", .85, kind=9),
        "road_edge": kit.mat("Kowloon depth/worn ivory markings", "#838486", .82),
        "steel": kit.mat("Kowloon depth/sooted steelwork", "#36343a", .68, .27),
        "slab": kit.mat("Kowloon depth/aggregate window bands", "#58504f", .81, kind=15),
        "streak": kit.mat("Kowloon depth/washed window reveals", "#817773", .78, kind=15),
        "glass": kit.mat("Kowloon depth/dark apartment glass", "#333340", .37),
        "warm": kit.mat("Kowloon depth/muted amber apartments", "#826a59", .65, emission=(.38, .20, .095)),
        "cool": kit.mat("Kowloon depth/green fluorescent service light", "#687e79", .58, emission=(.16, .29, .26)),
        "shutter": kit.mat("Kowloon depth/verdigris shutter", "#4b5b55", .56, .20),
        "awning": kit.mat("Kowloon depth/rain-faded folding awnings", "#556267", .56, .28, kind=16),
        "ac": kit.mat("Kowloon depth/aged air conditioner enamel", "#8d8a80", .64),
        "tank": kit.mat("Kowloon depth/dull rooftop tank", "#465665", .58, .15),
    }
    walls = [kit.mat(f"Kowloon depth/{name} plaster", color, .84, kind=15) for name, color in
             [("faded jade", "#5a6766"), ("dusty peach", "#796459"), ("water-stained lilac", "#675f69"),
              ("grey blue", "#545d68"), ("old ivory", "#827a68")]]
    _junction(kit, materials)

    lots = [
        ("West stair-front housing", -20.5, 10.7, "left", 6.4, 4.72, 4, 0, True),
        ("West back-court walk-up", -20.5, -16.4, "left", 6.2, 4.94, 5, 1, False),
        ("Rear east electrical repair", 17.1, -19.55, "rear", 5.8, 4.34, 3, 2, True),
        ("East stairwell apartments", 25.3, -14.6, "left", 6.25, 5.5, 5, 3, False),
        ("East market repair shops", 25.0, -5.85, "left", 7.10, 5.2, 3, 0, True),
        ("East market rooming house", 25.4, 3.75, "left", 6.40, 4.95, 4, 1, True),
        ("West service court skyline", -31.2, -31.98, "front", 6.35, 4.45, 6, 2, False),
        ("Rear east rooftop workshops", 29.95, -34.7, "front", 6.8, 5.6, 5, 3, True),
        ("North east municipal tower", 35.0, -50.5, "front", 8.7, 6.75, 7, 4, False),
        ("North raised communal flats", 10.4, -53.8, "front", 7.25, 6.10, 6, 0, False),
    ]
    for index, (label, x, z, facing, width, depth, floors, wall, shop) in enumerate(lots):
        front = Facade(kit, f"Kowloon depth/{label}", x, .028, z, facing)
        _walkup(front, width, depth, floors, walls[wall], materials, 117 + index * 19, shop)
