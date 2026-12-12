"""Paved blocks, road junctions, and covered traffic approaches for Machi."""


SET_EDGE = 6.0
GROUND_LIMIT = 180.0
VISIBLE_CURBS = 46.0
PORTAL_START = 54.0
PORTAL_END = 128.0

KONBINI_ROAD = (2.2, 5.5)
KONBINI_WEST = (-22.80, -19.10)
KONBINI_EAST = (20.20, 23.90)
KONBINI_NORTH = (-22.80, -19.10)
KONBINI_SOUTH = (16.60, 20.30)

STATION_ROAD = (2.35, 6.80)
STATION_WEST = (-27.60, -23.30)
STATION_EAST = (22.20, 26.50)
STATION_NORTH = (-24.00, -19.50)
STATION_SOUTH = (18.20, 22.40)
STATION_FAR_WALK = (6.80, 7.65)
STATION_DRIVES = ((-13.61, -9.55), (8.79, 14.39))


def surface(kit, label, x0, x1, z0, z1, y, material):
    vertices = [(x0, y, z0), (x0, y, z1), (x1, y, z1), (x1, y, z0)]
    kit.mesh(label, vertices, [(0, 1, 2, 3)], material)


def paving(kit, label, x0, x1, z0, z1, top, material, base=-.02):
    kit.box(label, ((x0 + x1) / 2, (top + base) / 2, (z0 + z1) / 2),
            (x1 - x0, top - base, z1 - z0), material)


def curbs(kit, label, x0, x1, z0, z1, top, material, *, length=.86, driveways=()):
    along_x = x1 - x0 > z1 - z0
    distance = x1 - x0 if along_x else z1 - z0
    count = max(1, round(distance / length))
    for i in range(count):
        t = (i + .5) / count
        x = x0 + (x1 - x0) * (t if along_x else .5)
        z = z0 + (z1 - z0) * (.5 if along_x else t)
        if any(lo < (x if along_x else z) < hi for lo, hi in driveways):
            continue
        size = (distance / count - .012, .125, z1 - z0) if along_x else (x1 - x0, .125, distance / count - .012)
        kit.box(label, (x, top - .0625, z), size, material, .012, segments=1)


def _runs(start, end, gaps):
    """Return the intervals that remain after opening junctions or driveways."""
    for lo, hi in sorted(gaps):
        if hi <= start or lo >= end:
            continue
        if lo > start:
            yield start, lo
        start = max(start, hi)
    if start < end:
        yield start, end


def _orient(along_x, lo, hi, left, right):
    return (lo, hi, left, right) if along_x else (left, right, lo, hi)


def _road_grid(horizontal, vertical):
    return ([(*length, *width) for length, width in horizontal] +
            [(*width, *length) for length, width in vertical])


def _covered(bounds, x, z):
    return any(x0 < x < x1 and z0 < z < z1 for x0, x1, z0, z1 in bounds)


def _ground(kit, district, asphalt, concrete, roads):
    # Overlap the bevel on the pinned central set by 3 cm.
    edge = SET_EDGE - .03
    end = GROUND_LIMIT
    for limits in [(-end, -edge, -end, end), (edge, end, -end, end),
                   (-edge, edge, -end, -edge), (-edge, edge, edge, end)]:
        surface(kit, "Continuous district ground", *limits,
                .0215 if district == "kowloon" else .0015, concrete if district == "kowloon" else asphalt)
    if district == "kowloon":
        return

    core = (-edge, edge, -edge, edge)
    walk = (-VISIBLE_CURBS, VISIBLE_CURBS, *STATION_FAR_WALK)
    bounds = [*roads, core] if district == "konbini" else [*roads, core, walk]
    x_cuts = sorted({-end, end, *(x for x0, x1, _, _ in bounds for x in (x0, x1))})
    z_cuts = sorted({-end, end, *(z for _, _, z0, z1 in bounds for z in (z0, z1))})
    for x0, x1 in zip(x_cuts, x_cuts[1:]):
        for z0, z1 in zip(z_cuts, z_cuts[1:]):
            if _covered(bounds, (x0 + x1) / 2, (z0 + z1) / 2):
                continue
            top = .1215 if district == "konbini" else (.037 if z0 >= STATION_FAR_WALK[1] else .020)
            paving(kit, "Supported district pavement", x0, x1, z0, z1, top, concrete)


def _street_edges(kit, along_x, extent, sides, low_line, high_line, gaps, curb, paint, *, short=False):
    for start, end in _runs(*extent, gaps):
        if end - start <= .18:
            continue
        for band in ((sides[0] - .15, sides[0]), (sides[1], sides[1] + .15)):
            curbs(kit, "Junction curb stones", *_orient(along_x, start, end, *band), .134, curb,
                  length=1.05 if short else 1.35)
        for line in (low_line, high_line):
            surface(kit, "Continuing road edge stripe", *_orient(along_x, start, end, line - .041, line + .041), .006, paint)


def _driveway(kit, left, right, material):
    near, far = STATION_FAR_WALK
    bottom, low, high = -.02, .003, .039
    vertices = [(left, bottom, near), (right, bottom, near), (right, bottom, far), (left, bottom, far),
                (left, low, near), (right, low, near), (right, high, far), (left, high, far)]
    kit.mesh("Station/Dropped approach slab", vertices,
             [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (2, 6, 7, 3), (0, 3, 7, 4), (1, 5, 6, 2)],
             material)


def _station_edges(kit, concrete, curb, paint, seal):
    branches = (STATION_WEST, STATION_EAST)
    end = PORTAL_START
    # Respect the original service-court entrances at the centre and break
    # shoulder lines at the two new intersections.
    for start, stop in _runs(-end, end, [(-6, 6), *branches]):
        for line in (2.57, 5.80):
            surface(kit, "Highway edge stripe", start, stop, line - .041, line + .041, .006, paint)
    for direction in (-1, 1):
        for i in range(34):
            x = (7.3 if direction == 1 else -6.7) + direction * i * 1.4
            if abs(x) >= end or any(lo - .42 < x < hi + .42 for lo, hi in branches):
                continue
            surface(kit, "Highway lane dash", x - .40, x + .40, 4.125, 4.225, .006, paint)
    # Drop whole stones in front of the reception bays and both overflow lots.
    entrances = ((-15.4, -9.9), (6, 8.50), (12.25, 17.10))
    for start, stop in _runs(-VISIBLE_CURBS, VISIBLE_CURBS, [(-6, 6), *branches]):
        curbs(kit, "Forecourt service curb", start, stop, 2.19, 2.35, .126, curb, length=1.20,
              driveways=entrances)
    for start, stop in _runs(-VISIBLE_CURBS, VISIBLE_CURBS, [*STATION_DRIVES, *branches]):
        paving(kit, "Station/Supported roadside sidewalk", start, stop, *STATION_FAR_WALK, .120, concrete)
        curbs(kit, "Station/Far roadside curb", start, stop, 6.80, 6.98, .126, curb, length=1.15)
    for left, right in STATION_DRIVES:
        _driveway(kit, left, right, concrete)
    for start, stop in _runs(-17, 17, STATION_DRIVES):
        surface(kit, "Highway patched seam", start, stop, 6.48, 6.59, .004, seal)


def _side_road_markings(kit, along_x, extent, sides, crossings, paint):
    center = sum(sides) / 2
    for start, stop in _runs(*extent, crossings):
        for offset in (sides[0] + .25, sides[1] - .25):
            surface(kit, "Station/Service road shoulder", *_orient(along_x, start, stop, offset - .028, offset + .028),
                    .006, paint)
        mark = start + .45
        while mark + .66 < stop:
            surface(kit, "Station/Service road centre dash", *_orient(along_x, mark, mark + .66, center - .034, center + .034),
                    .006, paint)
            mark += 2.4


def _portal(kit, along_x, direction, corridor, wall, liner, coping, lamp):
    def box(label, along, y, across, length, height, width, material):
        label = f"Covered road/{'X' if along_x else 'Z'}{'+' if direction > 0 else '-'}/{label}"
        center = (direction * along, y, across) if along_x else (across, y, direction * along)
        size = (length, height, width) if along_x else (width, height, length)
        kit.box(label, center, size, material)

    inner_left, inner_right = corridor
    width = inner_right - inner_left
    middle = (inner_left + inner_right) / 2
    length = PORTAL_END - PORTAL_START
    center = (PORTAL_END + PORTAL_START) / 2
    for side, edge in ((-1, inner_left), (1, inner_right)):
        box("Continuous retaining wall", center, 2.045, edge + side * .30, length, 4.19, .60, liner)
        box("Pier at tunnel mouth", PORTAL_START + .36, 2.08, edge + side * .34, .72, 4.24, .70, wall)
        box("Roadside parapet", center, 4.78, edge + side * .39, length, .40, .25, coping)
        # The open approach retains a shoulder on both sides up to the mouth.
        box("Approach wing wall", PORTAL_START - 1.35, .48, edge + side * .30, 2.7, 1.04, .43, wall)
    box("Continuous opaque deck", center, 4.37, middle, length, .54, width + 1.22, wall)
    box("End beam above the mouth", PORTAL_START + .25, 4.40, middle, .50, .61, width + 1.45, coping)
    for along in (57, 68, 82, 97):
        box("Recessed tunnel light", along, 4.074, middle, .57, .045, .13, lamp)


def build_streets(kit, district):
    asphalt = kit.mat("Existing asphalt continuation", "#2a303c", .733, kind=4)
    concrete = kit.mat("Existing concrete continuation", "#4b5363", .733, kind=9)
    curb = kit.mat("Curb stones", "#626976", .83, kind=15)
    paint = kit.mat("Worn road paint", "#9aa3a9", .7)
    seal = kit.mat("Asphalt repairs", "#262b34", .83, kind=4)
    if district == "kowloon":
        _ground(kit, district, asphalt, concrete, [])
        return curb, paint

    limit = (-GROUND_LIMIT, GROUND_LIMIT)
    if district == "konbini":
        west, east, north, south = KONBINI_WEST, KONBINI_EAST, KONBINI_NORTH, KONBINI_SOUTH
        main = KONBINI_ROAD
        horizontal = [(limit, main), ((west[0], east[1]), north), ((west[0], east[1]), south)]
        vertical = [(limit, main), ((north[0], south[1]), west), ((north[0], south[1]), east)]
    else:
        west, east, north, south = STATION_WEST, STATION_EAST, STATION_NORTH, STATION_SOUTH
        main = STATION_ROAD
        horizontal = [(limit, main), ((west[0], east[1]), north), ((west[0], east[1]), south)]
        vertical = [((north[0], south[1]), west), ((north[0], south[1]), east)]
    _ground(kit, district, asphalt, concrete, _road_grid(horizontal, vertical))

    if district == "konbini":
        extent = (-VISIBLE_CURBS, VISIBLE_CURBS)
        _street_edges(kit, True, extent, main, 2.44, 5.26, [(-SET_EDGE, SET_EDGE), west, east], curb, paint)
        _street_edges(kit, False, extent, main, 2.44, 5.26, [(-SET_EDGE, SET_EDGE), north, south], curb, paint)
        for length, branch in horizontal[1:]:
            _street_edges(kit, True, length, branch, branch[0] + .24, branch[1] - .24, [west, main, east], curb, paint, short=True)
        for length, branch in vertical[1:]:
            _street_edges(kit, False, length, branch, branch[0] + .24, branch[1] - .24, [north, main, south], curb, paint, short=True)
    else:
        _station_edges(kit, concrete, curb, paint, seal)
        for length, branch in horizontal[1:]:
            _side_road_markings(kit, True, length, branch, [west, east], paint)
        for length, branch in vertical:
            _side_road_markings(kit, False, length, branch, [north, main, south], paint)

    wall = kit.mat("Road underpass precast concrete", "#686773", .84, kind=15)
    liner = kit.mat("Road underpass shaded concrete", "#44454b", .88, kind=15)
    coping = kit.mat("Road underpass edge coping", "#7b7980", .78, kind=15)
    lamp = kit.mat("Road underpass ceiling light", "#d7cdb5", .5, emission=(.77, .61, .40))
    for direction in (-1, 1):
        _portal(kit, True, direction, main, wall, liner, coping, lamp)
        if district == "konbini":
            _portal(kit, False, direction, main, wall, liner, coping, lamp)
    return curb, paint
