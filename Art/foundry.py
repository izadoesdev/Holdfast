"""Bake Foundry's street survey, relief and field textures with python Art/foundry.py."""
import base64
import json
from collections import Counter, deque
from math import atan2, cos, degrees, hypot, radians, sin
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import binary_closing, distance_transform_edt, gaussian_filter, label, maximum_filter, maximum_filter1d, minimum_filter1d
from scipy.spatial import cKDTree

import ground
from ground import H, NORTH, SHRUBS, SPAN, TREES, W, X, Z, distance, ease, inset, path, project, reserve, saturate
from hud import FIELD as OUT, output, save
from paint import image, noise, rgb

WORKS, PARK, SQUARE, _, HEIGHTS = TOWNS = [(370,300),(435,694),(640,512),(845,330),(910,724)]
BASES = [(238,176),(1042,848),(158,936),(1134,80)]
SITES = [(462,370),(618,588),(818,654)]
TOWERS = {"Slab":31,"CourtTower":22}


def reflect(nodes):
    return [(W-x,H-z) for x,z in nodes[::-1]]


# The two old arterial roads straighten into a cross at the civic square.
# Mirror the approach bends and junctions, then fit the side streets to each district.
# No two routes share a stretch. A road that joins another ends on one of its nodes.
MILL = [(-44,86),(116,110),(184,148),(228,163),(264,160),(293,219),
        (312,278),(335,298),WORKS,(419,301),(469,325),(489,381),
        (512,440),(546,493),(582,511),(612,512)]
RIDGE = [(199,894),(294,851),(343.7,794.4),(354,776),(370.3,740.1),(389,711),
         (415,694),PARK,(483,694),(531,678),(574,638),(629,611),(640,570),(640,544)]
BELT = [(-44,288),(106,302),(214,268),(312,278)]
WEST = [(184,148),(184,225),(214,268),(228,293.6),(237,362),(207,454),(205.3,484.1),(231,571),
        (281,661),(311,716),(354,776)]
CROSS = [(370,224),WORKS,(369.6,326),(370,361),(390,438),(467,480),(546,493)]
SPINE = [(419,301),(533,270),(621,282),(708,300),(797,330)]
LINK = [(228,293.6),(286,372),(328.1,397.7),(390,438),(420,508),(396,590),(435,643),PARK,(435,751),
        (485,810),(551,855),(580,939),(552,1070)]
SIDE = [(-40,795),(126,781),(206,749),(311,716),(389,711)]
ESTATE = [(354,776),(435,751),(484,747.4),(522,750),(615,772),(698,819),(753,880),(767,1070)]
ROADS = [
    (9,MILL+[SQUARE]+reflect(MILL)), (8,[(148,949),(139,915),(154,899)]+RIDGE+[SQUARE]+reflect(RIDGE)+[(1122,131),(1157,108),(1144,67)]),
    (6,[(228,-52),(228,163)]),(6,[(1052,1076),(1052,861)]),
    (6,[(148,1076),(148,949)]),(6,[(1144,-52),(1144,67)]),
    (6.2,BELT),(6.2,reflect(BELT)),(6,WEST),(6,reflect(WEST)),
    (6,CROSS),(6,reflect(CROSS)),(6.5,SPINE),(6.5,reflect(SPINE)),
    (5.4,LINK),(5.4,reflect(LINK)),(6,SIDE),(6,reflect(SIDE)),
    (6,ESTATE),(6,reflect(ESTATE)),
    # Freight yards, hill roads and the long wooded bypasses.
    (6,[(370,224),(366,161),(354,98),(328,-45)]),
    (6,[(910,800),(928,875),(957,940),(993,1072)]),
    (4.5,[(228,163),(354,98),(458,115),(527,144)]),
    (4.5,[(1052,861),(957,940),(851,930),(753,880)]),
    (4.6,[(148,949),(85,909),(68,841),(126,781),(128,687),(85,574),
          (106,470),(106,302),(116,110),(66,-42)]),
    (4.6,[(1144,67),(1211,138),(1215,207),(1154,243),(1173,376),(1195,450),
          (1184,558),(1174,722),(1164,914),(1200,1072)]),
    (6,[(-45,560),(85,574),(231,571),(320,548),(420,508),(491,514),(546,493)]),
    (6,[(1325,442),(1195,450),(1049,453),(972,468),(860,516),(791,508),(734,531)]),
    (6,[(294,851),(381,902),(485,810)]),
    (4.4,[(381,902),(380,972),(343,1072)]),
    (4.4,[(986,173),(970,111),(940,-40)]),
    (6,[(986,173),(906,140),(795,214)]),
    (4.5,[(615,772),(638,708),(574,638)]),
    (4.5,[(665,252),(642,316),(706,386)]),
    # The old rolling mill, truck scales and machine shops.
    (6,[(293,219),(370,224),(426,232),(468,257),(469,325)]),
    (4.1,[(312,278),(352,254),(419,255),(468,257),(533,270)]),
    (4.2,[(286,372),(320,353),(370,361),(423,368),(460,382),(489,381)]),
    (4.4,[(335,298),(333,329),(320,353),(318.4,372.8),(328.1,397.7)]),
    (4.1,[(419,255),(419,301),(423,368),(445,421),(467,480)]),
    (3.8,[(237,362),(286,372),(272,449),(231,571)]),
    # North Park. A crescent on the high side and a foot-only meadow in the west.
    (6,[(281,661),(337,628),(396,590),(468,596),(546,576),(582,511)]),
    (4.5,[(435,643),(476,639),(531,678),(522,750)]),
    (4.1,[(389,711),(389,739),(435,751)]),(4.1,[(484,747.4),(487.5,721.3),(483,694),(476,639)]),
    (3.8,[(396,590),(387,654),(389,711)]),
    (4.1,[(522,750),(583,721),(638,708)]),
    (4.2,[(294,851),(243,827),(206,749),(231,571)]),
    # Union's inner boulevard, the back streets of the theatre block and a tram loop.
    (6,[(582,511),(585,554),(603,568),(640,570),(682,568),(699,553),(698,513)]),
    (6,[(582,511),(581,470),(598,455),(640,454),(680,456),(696,468),(698,513)]),
    (4.2,[(489,381),(553,395),(590,414),(598,455)]),
    (4.4,[(640,454),(629,414),(590,414),(546,445),(512,440)]),
    (4.2,[(546,493),(546,542),(546,576),(574,638)]),
    (4.2,[(546,576),(564,594),(603,568)]),
    (4.1,[(734,531),(737,490),(734,448),(706,386)]),
    (4.1,[(682,568),(705,606),(771,628),(791,508)]),
    (4.2,[(629,611),(664,610),(705,606),(737,564),(734,531)]),
    (4.2,[(696,468),(734,448),(814,429),(852,487),(860,516)]),
    (3.8,[(737,490),(760,483),(782,478),(813,478),(852,487)]),
    (4.1,[(533,270),(558,319),(542,354),(553,395)]),
    (4.4,[(489,381),(542,354),(597,340),(642,316),(708,300)]),
    (4.1,[(638,708),(689,699),(729,658),(771,628)]),
    (4.6,[(698,819),(719,775),(689,699),(664,610)]),
    # Rail Yard. Keep sidings level between two parallel loading streets.
    (6,[(845,273),(845,214)]),
    (6,[(706,386),(760,375),(845,381),(918,377),(999,363)]),
    (4.4,[(795,214),(845,214),(880,218.6),(914,218),(936.3,229.6)]),
    (4.2,[(708,300),(745,276),(758,274)]),
    (4.4,[(797,330),(805,374),(814,429),(884,434),(918,377),(918,330),(918.5,305),(909.7,283.9)]),
    (4.2,[(918,377),(972,468),(943,549),(951,599)]),
    # Heights. Stagger the ends of the rows to break sight into the hill estate.
    (6,[(791,508),(813,571),(890,586),(951,599),(994,652),(968,746)]),
    (4.2,[(860,516),(858,621),(857,675),(861,723),(864,768),(910,800)]),
    # The way across the flats that South Works has over its yard.
    (4.2,[(910.4,698),(884,691),(857,675)]),
    (4.5,[(791,643),(821,637),(857,675),(910,663),(965,675),(994,652)]),
    (4.4,[(968,746),(957,789),(910,800),(855,811),(811,699)]),
    (4.1,[(890,586),(924.3,515.3),(945.8,492.7),(972,468)]),
    (4.3,[(1074.7,539.9),(1084.4,559.8),(1088,583),(1066,756)]),
]

# Abandoned standard-gauge railway. The switches and worn paths are ground paint,
# never invisible collision. Reserve the ballast shoulders before placing walls.
MAIN = [(-40,484),(108,430),(174,369),(300,246),(452,198),(592,226),
        (709,291),(787,296),(905,296),(983,300),(1105,374),(1316,557)]
RAILS = [MAIN]+[[(709,291),(767,296+shift),(836,296+shift),(920,296+shift),(983,300)]
                for shift in (-14,-7,7)]

# Families of strips share a turn along the contour. Bearing from north, bend
# in metres, crops in order across the run, boundary in survey coordinates.
# Plough, Stubble, Hay meadow, Grazing. Leave the quarry and coppices wild.
FIELDS = [
    # The long backs of the ridge farms, broken at the high lane.
    (65, 3,"SHGPS",[(-220,901),(82,919),(147,960),(147,1190),(-220,1220)]),
    (86,-2,"GPH",[(-172,803),(120,785),(69,843),(82,916),(-180,896)]),
    (-13,4,"SPHSGP",[(166,973),(201,928),(239,901),(299,856),(381,908),(322,1182),(149,1182)]),
    (41, 2,"HS",[(300,850),(379,898),(471,815),(379,786),(350,792)]),
    (8,-3,"GHSP",[(388,901),(370,1014),(348,1150),(518,1160),(521,942),(457,926)]),
    (102,2,"SPGH",[(526,943),(528,1158),(753,1140),(750,919),(685,908),(667,943)]),
    (-29,3,"HGS",[(759,891),(764,1160),(1001,1162),(956,951),(847,936)]),
    # Above Heights and down to the east cutting.
    (101,3,"PGSH",[(967,949),(1005,1143),(1172,1143),(1162,919),(1074,877),(1055,856)]),
    (76,-2,"SHG",[(1109,890),(1158,917),(1167,739),(1084,764),(1107,827)]),
    (19,-4,"HPSG",[(1170,919),(1208,1156),(1462,1154),(1449,970),(1264,941)]),
    (79, 2,"GSPH",[(1242,929),(1449,966),(1432,728),(1194,728),(1231,815)]),
    (88,-4,"SHGPSH",[(1180,720),(1425,722),(1423,653),(1197,453)]),
    (3,1,"GH",[(1135,485),(1157,548),(1182,569),(1188,483)]),
    (49,2,"PSG",[(1200,447),(1425,451),(1425,645)]),
    (39,-2,"HS",[(1114,417),(1168,362),(1192,445),(1140,447)]),
    (14, 3,"SPHGS",[(1191,299),(1196,446),(1433,443),(1404,200),(1218,211)]),
    # South of the freight line. The strips above the junction face the barns.
    (77,-3,"HPSG",[(1219,205),(1412,196),(1437,-156),(1151,-129),(1152,61),(1210,136)]),
    (132,2,"GSHP",[(996,182),(1080,274),(1208,224),(1142,91)]),
    (11, 3,"SPGH",[(934,-182),(1141,-137),(1139,67),(994,164)]),
    (-23,-4,"PSHGS",[(712,135),(796,202),(910,132),(979,157),(929,-178),(722,-165)]),
    (75, 3,"SHGP",[(524,108),(594,130),(699,127),(714,-180),(524,-158)]),
    (8, -3,"GPSH",[(360,95),(457,111),(519,138),(518,-157),(331,-178)]),
    (59, 1,"HS",[(386,114),(483,132),(520,148),(455,184),(386,172)]),
    # The old mill approach, rail embankment and west bypass.
    (96,-1,"GSP",[(232,141),(346,93),(325,-175),(231,-182)]),
    (16, 2,"PSH",[(116,100),(224,150),(223,-185),(38,-143)]),
    (-21,-2,"SGHP",[(-164,56),(105,103),(30,-156),(-193,-145)]),
    (85, 3,"SGPSH",[(-190,266),(99,298),(112,116),(-191,59)]),
    (4, 1,"HG",[(109,295),(181,270),(177,151),(119,114)]),
    (65,-2,"GS",[(193,218),(275,206),(305,270),(222,264),(189,230)]),
    (108,3,"PSHG",[(-180,529),(104,425),(101,310),(-174,280)]),
    (133,1,"SH",[(112,423),(116,309),(210,274),(213,311)]),
    (75,-1,"GH",[(-143,537),(80,570),(99,439),(-39,494)]),
    (98, 4,"SHGHS",[(-217,804),(117,776),(71,587),(-187,551)]),
    (11, 1,"GH",[(208,738),(281,715),(233,586),(210,616)]),
]

# Twin wheel runs from the barns, gates and bends to the grass headlands.
FARM_TRACKS = [
    [(371,982),(345,983),(288,976),(237,967),(192,960),(149,961)],
    [(45,797),(41,817),(48,857),(80,906)],
    [(767,978),(811,981),(889,973),(944,961),(959,944)],
    [(1167,915),(1192,922),(1243,939),(1312,953)],
    [(1183,585),(1196,594),(1232,623),(1262,651),(1319,700)],
    [(1214,207),(1236,210),(1291,206),(1334,199)],
    [(964,84),(940,79),(892,76),(834,80),(795,85),(747,96),(706,101)],
    [(367,102),(382,85),(438,64),(485,50),(514,43)],
    [(110,207),(97,212),(60,215),(17,219),(-60,230)],
    [(105,350),(79,349),(34,356),(-65,379)],
    [(82,615),(61,613),(15,617),(-40,625)],
]

# A formal recreation ground and a former quarry reclaimed as a hillside park.
GREENS = [(340,684,39,42),(763,748,36,52),(585,335,25,20),(991,446,22,32)]
PITCH = (340,675)
COURT = (747,722)
WALKS = [[(311,716),(331,705),(356,704),(361,686),(360,653),(343,643),(337,628)],
         [(281,661),(310,658),(320,675),(323,697),(331,705),(377,705),(389,711)],
         [(320,675),(323,650),(343,643)],[(361,686),(389,711)],
         [(719,775),(735,742),(761,740),(788,740),(798,774),(771,792),(747,778),(735,742)],
         [(689,699),(735,702),(762,702),(802,698),(857,675)],[(762,702),(767,722),(761,740)]]
POSTS = {(x,z):[(x+u,z+v) for u in (-17,17) for v in (-17,17)] for x,z in TOWNS}
OBJECTIVES = TOWNS+[post for group in POSTS.values() for post in group]
# Trees set into the forecourt strips, away from the tram stops and tower doors.
SQUARE_TREES = [(7,14),(7,20),(-7,-15),(-7,-21),(-9,25),(-9,31),(9,-31),
                (-26,-13),(-26,-21),(26,13),(26,21),(21,26),(-21,-26)]
LANDMARK = dict(ground.STREET_PROPS,CourtWall=1.9,YardWall=3.6,KilnStack=1.8,ClockHall=3.5,Granary=3,SaltBench=1.4)
HALF = ground.half_sizes(json.loads((OUT/"Architecture.json").read_text())["buildings"])
HALF.update({name:(8.5,5.25) for name in TOWERS})
# How far from the middle of a house its garden and terraced earth reach. Rock breaks through only beyond.
GROUNDS = 28
PAVEMENT = 1.5


def easements(verge,rail):
    # Preserve foot passage from both opening companies to the two closest blocks.
    alleys=Image.new("L",(W+1,H+1),255)
    for a,b in BASES[:2]:
        start=(a+6,b+5) if a<W/2 else (a-6,b-5)
        side=1 if a<W/2 else -1
        for (x,z),posts in POSTS.items():
            for i,post in enumerate(sorted(posts,key=lambda p:hypot(p[0]-a,p[1]-b))[:2]):
                route=[start,post]
                if (x,z)==SQUARE:
                    bends=[(-45,-45),(-29,-29)] if i==0 else [(-60,-30),(-54,0),(-17,0)]
                    route[1:1]=[(x+side*u,z+side*v) for u,v in bends]
                elif (x,z)==(HEIGHTS if a<W/2 else WORKS):
                    route[1:1]=[(640+side*u,512+side*v) for u,v in [(-47,-47),(47,47)]]
                ImageDraw.Draw(alleys).line(route,0,2)
    clear=np.minimum(np.minimum(verge-1.5,rail-1.5),distance_transform_edt(alleys)-.9).astype("f")
    for x,z in BASES: reserve(clear,x,z,64)
    for x,z in SITES: reserve(clear,x,z,12)
    for x,z in OBJECTIVES: reserve(clear,x,z,8.5)
    return clear


def bearings(p):
    normal=np.gradient(p,axis=0)[:,::-1]*(-1,1)
    return normal/np.linalg.norm(normal,axis=1)[:,None]


def street_rows():
    # Give a whole row the bearing of the kerb, including on bends.
    for w,nodes in ROADS:
        p=path(nodes)
        yield w,p,bearings(p)


def lot_clearance(name):
    if name in HALF:
        return ground.house_clearance(*HALF[name])
    r=LANDMARK.get(name,2.7 if name=="Cistern" else 2)
    return r,3.6 if name=="Stores" else r+.75


def buildings(clear):
    """Every house, tank and yard wall stands on its own line of foundry_lots.json: model, x, z, bearing, and whether it fell
    before the battle. Move one there and nothing else moves. South Works is laid out for Holdout: no way in passes a window
    within rifle range for longer than one hit takes. For a way in of L metres with S in view of a window, walked at v against
    h hits a second, S/L <= min(1, v/(hL)). The worst was 5.9 expected hits and is .96. Which house the computer is sent to
    first still decided 44 to 91 of 160 battles, so play it again before anything there moves."""
    lots=[]
    for name,x,z,yaw,*fallen in json.loads(Path(__file__).with_name("foundry_lots.json").read_text()):
        radius,span=lot_clearance(name)
        p=dict(model=name,x=x,z=z,yaw=yaw,radius=radius,size=1)
        if name in LANDMARK: p.update(model="Landmark",variety=name)
        if fallen: p["fallen"]=True
        lots.append(p)
        reserve(clear,x,z,span+1)
    for u,v in SQUARE_TREES:
        reserve(clear,640+u,512+v,1.3)
    return lots


def hills(X,Z):
    patch=ground.rolling(np.random.default_rng(1141),X,Z)
    # Old spoil tips and quarried shoulders sit above a shallow rail cutting.
    broad,fold,chip=map(patch,(13,42,136))
    u=X+6*fold+2*chip
    v=Z+6*patch(33)+2*patch(135)
    h=15+1.9*broad+.55*fold+.19*chip
    for a,b,rx,rz,lean,rise in [
            (820,741,205,146,-.53,18),(443,738,222,173,.46,10),(623,500,163,113,-.4,3),
            (286,281,155,102,-.3,-4),(918,311,241,105,.25,-6),(596,212,208,106,-.3,-3),
            (638,897,85,61,.4,12),(65,710,75,221,-.13,16),(1140,562,91,177,.5,15),
            (222,502,84,147,-.26,14),(590,76,128,52,-.5,7),(458,536,98,53,-.2,-5)]:
        h+=rise*np.exp(-((X-a+lean*(Z-b))/rx)**2-((Z-b)/rz)**2)
    for x,z,rx,rz,lean in [(293,550,46,83,.56),(488,204,68,38,.74),(754,847,74,39,-.4),
                           (1063,370,81,41,-1),(1183,805,41,98,-.38),(637,661,61,31,.33),
                           (122,504,48,97,.52),(268,843,58,52,-.5),(1017,565,40,78,.67)]:
        d=np.hypot((u-x+lean*(v-z))/rx,(v-z)/rz)
        h+=5.5*ease((1.35-d)*2.2)+4*ease((.84-d)*3.9)+3*ease((.48-d)*5)
    return h


def outskirts(x,z,past):
    # Higher country closes the view past the last farms.
    patch=ground.rolling(np.random.default_rng(4409),x,z)
    return hills(x,z)+(7+13*patch(5)+6*patch(9)+1.6*patch(29))*ease((past-30)/260)


def relief(lots,verge,rail):
    """The ground, and where earth was cut away or filled up for a street."""
    h=hills(X,Z)
    h+=(10.5+1.45*np.cos(X/190)-h)*ease((50-rail)/44)
    # North Park and Heights lie on the same level: whoever comes from the east climbs no more than from the west.
    for (x,z),alt in zip(TOWNS,[12,23,18,10,23]):
        h+=(alt-h)*ease((115-np.hypot(X-x,Z-z))/74)
    for x,z in BASES:
        h+=(15-h)*ease((161-np.hypot(X-x,Z-z))/90)
    # Level the railway through the sidings. The outlying line can climb gently.
    grade=gaussian_filter(h,44)
    grade+=(10.25-grade)*ease((245-np.hypot(X-845,(Z-296)*1.6))/117)
    h+=(grade-h)*ease((48-np.minimum(verge,rail))/34)
    for x,z in BASES:
        h+=(15-h)*ease((140-np.hypot(X-x,Z-z))/75)
    yards=np.min([np.maximum(abs(X-x),abs(Z-z)) for x,z in BASES],axis=0)-44
    grown,h=h,ground.graded(h,ROADS,verge,yards)
    laid=ease(2*abs(h-grown))
    for (x,z),rx,rz in [(PITCH,16,25),(COURT,9,16)]:
        border=np.maximum(abs(X-x)-rx,abs(Z-z)-rz)
        h+=(h[z,x]-h)*ease((19-border)/19)
    return ground.terraces(h,np.minimum(verge,rail),lots,HALF,SITES),laid


# Leave the low scrub at the exposed edges and stop at the plough line.
COPSES = [
    [(150,400),(163,390),(188,406),(180,439),(158,454),(139,427)],
    [(317,129),(341,118),(349,134),(333,143),(324,142)],
    [(580,141),(634,135),(641,147),(619,164),(596,159)],
    [(1049,300),(1113,282),(1117,300),(1106,312),(1086,311)],
    [(1105,592),(1127,572),(1150,576),(1152,600),(1131,615),(1117,608)],
    [(957,858),(977,848),(987,872),(974,892),(956,884)],
    [(607,903),(626,889),(654,892),(658,916),(639,926),(616,919)],
    [(233,765),(263,751),(294,751),(279,770),(256,777)],
    [(129,620),(145,606),(169,616),(186,662),(166,679),(143,663)],
]
RIDES = [
    [(111,638),(141,642),(164,650),(193,660),(206,671)],
    [(1088,577),(1112,590),(1137,599),(1153,610),(1178,614)],
    [(575,906),(613,912),(641,906),(655,893),(676,878)],
]

# Breaks in the thorn banks are entrances. Match run lengths on the
# two approaches, following each farm's own headlands and wheel tracks.
HEDGES = [
    (18,[(127,105),(147,114)]), (18,[(1148,745),(1129,750)]),
    (20,[(163,122),(185,132)]), (20,[(1108,846),(1109,867)]),
    (42,[(9,289),(56,294)]), (42,[(1251,728),(1206,728)]),
    (60,[(78,219),(42,222),(11,226)]), (60,[(1192,597),(1228,627),(1251,649)]),
    (48,[(385,76),(409,66),(437,59)]), (48,[(814,976),(841,974),(866,970)]),
    (40,[(444,58),(486,45)]), (40,[(874,970),(917,963)]),
    (46,[(397,174),(445,182)]), (46,[(1165,1010),(1164,960)]),
    (60,[(13,458),(73,436)]), (60,[(751,1008),(750,944)]),
    (54,[(599,130),(657,128)]), (54,[(1268,507),(1225,469)]),
    (48,[(520,1002),(521,951)]), (62,[(354,989),(314,985),(282,980)]),
    (46,[(76,620),(51,618),(26,621)]), (48,[(76,779),(23,783)]),
    (50,[(1001,187),(1038,228)]), (64,[(919,82),(883,81),(851,84)]),
]

# Integer survey steps (3,2) join the 3.6 m rails. Separate runs leave
# wagon gates, with the barn's straw rolls against its rear wall.
PADDOCKS = [
    (216,246,-2,-3,4), (233,248,3,-2,3),
    (1116,876,2,-3,4), (1131,854,2,-3,3),
    (410,81,3,-2,5), (439,74,3,-2,5),
    (852,968,3,-2,5), (880,963,3,-2,5),
    (318,861,3,2,7), (349,881,3,2,5),
    (1020,169,3,-2,6), (1047,156,3,-2,5),
]


# Shelterbelts along the farm borders and the bypasses. Each has its counterpart
# at the same distance from the other army, most of them turned about the square.
BELTS = [
    [(120,318),(121,468),(102,562)], [(98,588),(222,586)], [(292,440),(278,500),(250,548)],
    [(535,936),(660,935),(678,912)], [(532,117),(594,139),(690,136)],
    [(395,895),(455,918),(518,934)], [(885,88),(795,97),(762,105)],
    [(340,972),(288,966),(222,952)], [(940,64),(990,66),(1055,64)],
    [(775,968),(811,971),(885,962)], [(505,56),(445,73),(400,92)],
    [(600,783),(620,791),(690,833),(738,882)], [(640,254),(560,223),(500,214)],
]
BELTS += [reflect(line) for line in BELTS[:3]]


def banks():
    for length,nodes in HEDGES:
        run=path(nodes)
        assert len(run)>=5*length
        yield run[:5*length]


def fence(growth,clear,runs,**variety):
    for a,b,u,v,count in runs:
        yaw=round(degrees(atan2(-v,u)),2)
        for i in range(count):
            x,z=a+i*u,b+i*v
            assert clear[z,x]>=2, ("Obstructed rail",x,z)
            growth.append(dict(model="SplitRail",x=x,z=z,yaw=yaw,size=1,radius=0,**variety))


# Narrow plots behind the printworks. The two cross paths meet at a
# break in the palings and leave the diagonals towards Heights open.
GARDEN_PATHS = [
    [(725,587),(738,596),(745,601),(759,611),(773,618)],
    [(759,577),(754,587),(745,601),(738,611),(734,616)],
]

GARDEN_YAW = degrees(atan2(-2,3))
BED_COLOURS = {"P":"#503e31","S":"#a68652","G":"#475027"}
# How readily scrub takes within 13 m of a house.
YARD_GROWTH = .33
TRAILS = [(2.24,r) for r in WALKS+RIDES]+[(1.48,r) for r in GARDEN_PATHS]


def garden(t,u,x=749,z=596):
    c,s=cos(radians(GARDEN_YAW)),sin(radians(GARDEN_YAW))
    return x+c*t+s*u,z-s*t+c*u


def beds():
    # Cut back rows, winter greens and newly forked ground.
    for t,u,length,rows in [(-8,-2,9,"PPG"),(10,-1.8,12,"GPS"),(-8,12,10,"SGPP"),
                            (8,12,9,"PGG"),(6,-11,6,"SPP")]:
        for i,crop in enumerate(rows):
            side=u+1.8*(i-(len(rows)-1)/2)
            yield garden(t,side),length,crop


def allotments(growth,clear):
    fence(growth,clear,[(737,589,3,2,3),(752,599,3,2,4),(731,610,-3,-2,2),(740,616,3,2,2)],variety="Paling")
    for x,z in [(739,586),(765,608),(729,610),(741,614)]:
        assert clear[z,x]>=2, ("Obstructed fruit tree",x,z)
        growth.append(dict(model=f"Sapling{x%4}",x=x,z=z,yaw=(x*7+z*19)%360,size=.78+.04*(x%4),radius=0))
    for t,u,count in [(-11,2,6),(4,2.6,5),(-10,17,5)]:
        for i in range(count):
            x,z=map(round,garden(t+i*1.52,u))
            assert clear[z,x]>.8, ("Obstructed fruit bush",x,z)
            growth.append(dict(model=f"Hawthorn{i%4}",x=x,z=z,yaw=91*i%360,size=.49+.07*(i%4),radius=0))


# Yards beside a block of flats that a tank can only leave one way, once the rubble lies there. No tree stands in it.
YARD_EXITS = [(1040,726)]


def planting(lots,clear,verge,h):
    """Plant around the finished streets and houses: what has a set place first, then woods, yards and open ground."""
    growth=[]
    slope=np.hypot(*np.gradient(h))
    for (x,z),rx,rz in [(PITCH,18,27),(COURT,11,18)]:
        clear[z-rz:z+rz+1,x-rx:x+rx+1]=0
    for x,z in YARD_EXITS: reserve(clear,x,z,2)

    # One species holds each patch of country. Copper maples stay a rare accent.
    rng=np.random.default_rng(371)
    patch,copper=(noise(rng,W+1,H+1,19) for _ in range(2))

    def grow(kind,x,z,small,large,space):
        if not (4<x<W-4 and 4<z<H-4) or clear[z,x]<space: return False
        rng=ground.dice("plant",x,z)
        if kind=="Tree": kind="Birch" if patch[z,x]>.25 else "Maple"
        p=dict(model=kind,x=x,z=z,yaw=rng.randrange(360),size=round(rng.uniform(small,large),2),
               radius=-1 if kind=="Tuft" else 0)
        if kind in TREES+SHRUBS: p["model"]=ground.shape(rng,kind)
        if kind=="Maple" and copper[z,x]>.42: p.update(model="Maple0",variety="Copper")
        if kind=="Stone": p["variety"]=rng.choice(("Scree","Ledge"))
        growth.append(p)
        reserve(clear,x,z,space)
        return True

    allotments(growth,clear)
    fence(growth,clear,PADDOCKS)
    for i,(u,v) in enumerate(SQUARE_TREES):
        growth.append(dict(model=f"Maple{i%4}",x=640+u,z=512+v,radius=0,size=.72+.04*(i%4),yaw=i*77%360))
    for p in growth: reserve(clear,p["x"],p["z"],1.8)
    hedges(growth,clear,slope)
    # Formal avenues stop at crossings, with one kind of tree to a street.
    for i,(w,p,normal) in enumerate(street_rows()):
        if w<5: continue
        kind=ground.dice("street",i).choice(TREES)
        for j in range(30,len(p),59):
            x,z=p[j]
            if min(hypot(x-a,z-b) for a,b in TOWNS)>220 and ground.dice("avenue",i,j).random()<.68: continue
            for side in (-1,1):
                grow(kind,*map(round,p[j]+side*normal[j]*(w/2+5.25)),.62,.98,2.48)

    fields=Image.new("L",(W+1,H+1))
    pen=ImageDraw.Draw(fields)
    for *_,corners in FIELDS: pen.polygon(corners,1)
    fields=np.asarray(fields)>0
    woodland(grow,growth,fields,slope)

    # Small trees and scrub in the parks and yards, scree under the ledges,
    # single trees and pairs out in the meadows, and tufts between.
    rng=np.random.default_rng(812)
    woods=.32*noise(rng,W+1,H+1,37)+.15*noise(rng,W+1,H+1,104)
    for x,z,rx,rz in GREENS:
        woods+=np.exp(-((X-x+.22*(Z-z))/rx)**2-((Z-z)/rz)**2)
    homes=np.full_like(h,99)
    for p in lots:
        if p["model"] in HALF: reserve(homes,p["x"],p["z"],p["radius"])
    woods+=YARD_GROWTH*(homes<13)
    walks=distance([(2,nodes) for nodes in WALKS])
    for i in range(26000):
        rng=ground.dice("ground",i)
        x,z=rng.randrange(5,W-4),rng.randrange(5,H-4)
        if clear[z,x]<.9 or walks[z,x]<1.5: continue
        if woods[z,x]>.49 and slope[z,x]<.28 and rng.random()<.46:
            grow("Tree",x,z,.6,.98,2.78)
        elif slope[z,x]>.31 and verge[z,x]>7 and rng.random()<.65:
            grow("Stone",x,z,.67,1.12,2.82)
        elif woods[z,x]>.31 and rng.random()<.19:
            grow("Hawthorn",x,z,.67,1.12,1.22)
        elif homes[z,x]>30 and not fields[z,x] and slope[z,x]<.2 and rng.random()<.012:
            grow("Tree",x,z,.76,1.05,2.78)
            if rng.random()<.45: grow("Tree",x+rng.choice((-5,5)),z+rng.randint(-3,3),.6,.92,2.2)
        elif rng.random()<.069:
            grow("Tuft",x,z,.67,1.12,.91)
    return growth


def hedges(growth,clear,slope):
    """Laid hedges in four-metre sections, end to end. The ragged ends taper into the gateways."""
    for i,run in enumerate(banks()):
        for x,z in run[5:-5].round().astype(int):
            assert clear[z,x]>=.8 and slope[z,x]<.2, ("Obstructed hedge",x,z)
        joints=run[::20]
        for j,(a,b) in enumerate(zip(joints,joints[1:])):
            end=j in (0,len(joints)-2)
            if j==0: a,b=b,a
            x,z=(a+b)/2
            growth.append(dict(model="HedgeEnd" if end else ground.shape(ground.dice("hedge",i,j),"Hedge"),
                               x=round(float(x),2),z=round(float(z),2),radius=0,size=1,
                               yaw=round(degrees(atan2(a[1]-b[1],b[0]-a[0])),1)))
        for x,z in run[::5].round().astype(int): reserve(clear,x,z,1.1)


def woodland(grow,growth,fields,slope):
    """Shelterbelts with a gap for vehicles every seventy metres, and woods that thin into young trees and scrub.
    A vehicle can always leave the gap it enters."""
    shape=Image.new("L",(W+1,H+1))
    pen=ImageDraw.Draw(shape)
    for corners in COPSES: pen.polygon(corners,1)
    interior=np.asarray(shape)>0
    wind=np.random.default_rng(594)
    edge=distance_transform_edt(interior)-distance_transform_edt(~interior)
    edge+=9+8*noise(wind,W+1,H+1,31)+4*noise(wind,W+1,H+1,83)+2*noise(wind,W+1,H+1,275)
    cover=np.where(edge>0,1,.3*saturate(edge/25+1)**4)
    cover[fields]=0
    width=5.8+1.7*noise(wind,W+1,H+1,64)
    order=wind.random(edge.shape)
    belt=np.zeros_like(interior)
    for line in BELTS:
        run=path(line)
        near=cKDTree(run)
        x0,z0=np.maximum(run.min(0)-12,5).astype(int)
        x1,z1=(run.max(0)+12).astype(int)
        z,x=np.mgrid[z0:min(z1,H-4),x0:min(x1,W-4)]
        away,at=near.query(np.stack([x,z],-1))
        # Five steps to the metre. Start with half a stretch, so the gaps stagger along the front.
        strip=(away<width[z,x])&((at/5+35)%70>10)
        belt[z[strip],x[strip]]=True
        fringe=(away<width[z,x]+3)&((at/5+35)%70>10)&~strip
        cover[z[fringe],x[fringe]]=np.maximum(cover[z[fringe],x[fringe]],.05)
    cover[belt]=1
    cover[slope>.27]=0
    rides=distance([(5,line) for line in RIDES]+[(3,line) for line in FARM_TRACKS])
    # At integer trunks Routes' 2.23 m wheel clearance covers exactly
    # four by four cell centres. Keep a way out between groups of trunks.
    wheel=np.ones((H,W),bool)
    for p in growth:
        if p["model"].startswith(TREES):
            wheel[p["z"]-2:p["z"]+2,p["x"]-2:p["x"]+2]=False
    sites=np.argwhere(order<cover)
    for z,x in sites[np.argsort(order[order<cover])].tolist():
        if rides[z,x]<1.62: continue
        rng=ground.dice("wood",x,z)
        full=cover[z,x]==1
        kind=rng.random()
        if kind<(.03 if full else .72):
            grow("Hawthorn" if kind<(.01 if full else .4) else "Sapling",x,z,.8,1.25,.95)
            continue
        passage=wheel[z-6:z+6,x-6:x+6].copy()
        passage[4:8,4:8]=False
        if label(passage)[1]>1: continue
        size=.18*min(1,max(0,edge[z,x])/8)
        if grow("Poplar" if belt[z,x] and rng.random()<.6 else "Tree",x,z,.6+size,.9+size,1.75 if belt[z,x] else 2.05):
            wheel[z-2:z+2,x-2:x+2]=False


def check_survey(h,roads,props):
    """Check the exported cell convention with the outer envelope of solid scenery."""
    layout=json.loads((OUT/"Foundry.json").read_bytes())
    assert layout["props"]==props
    packed=np.frombuffer(base64.b64decode(layout["roads"]),dtype=np.uint8)
    assert np.array_equal(np.unpackbits(packed,bitorder="little").reshape(H,W),roads)
    assert np.array_equal(np.fromfile(OUT/"FoundryHeights.bytes","<i2"),np.rint(h*100).ravel())


def passages(h,props,roads):
    """The service walks and the survey use the same unobstructed cells."""
    assert label(roads)[1]==1, "Broken street"
    dx,dz=np.diff(h,axis=1),np.diff(h,axis=0)
    grade=.5*np.hypot(dx[1:]+dx[:-1],dz[:,1:]+dz[:,:-1])
    assert grade[roads].max()<.32, "Steep street"
    over,where=ground.steepest(h,ROADS)
    assert over<.025, ("Steeper than a street is built",over,where)
    foot=np.ones_like(roads)
    wheel=foot.copy()
    doors=[]

    def solid(x,z,r,w,l,yaw,door=True):
        c,s=cos(radians(yaw)),sin(radians(yaw))
        f,u,v=inset(foot,x,z,15)
        t,_,_=inset(wheel,x,z,15)
        u,v=u+.5,v+.5
        if w:
            extra=.5*(abs(c)+abs(s))
            outside=(abs(u*c-v*s)>w+extra)|(abs(u*s+v*c)>l+extra)
            f &= outside
            t &= outside
            if door: doors.append((int(x-(r+1.2)*s),int(z-(r+1.2)*c)))
        dist=np.hypot(u,v)
        f &= dist>r+.55
        t &= dist>r+1.68

    for x,z in BASES:
        solid(x,z,6,0,0,0)
        assert np.ptp(inset(h,x,z,43)[0])==0, (x,z)
    for (x,z),name,yaw in zip(SITES,["Farm","Relay","Mill"],[12,0,-34]):
        solid(x,z,3.6,*HALF.get(name,(0,0)),yaw)
    for p in props:
        name=p["model"]
        if name.startswith(SHRUBS) or name=="Tuft": continue
        r=p["radius"]
        if name.startswith(TREES): r=.55
        if name=="Stone": r=1.7*p["size"]
        # The silos stand close to the kerb, so take the square they really stand on.
        if p.get("variety")=="Granary":
            solid(p["x"],p["z"],2.45,2.45,2.4,p["yaw"],door=False)
            continue
        if name=="Landmark": r+=.5
        solid(p["x"],p["z"],r,*HALF.get(name,(0,0)),p["yaw"])
    for x,z in TOWNS:
        structures=[p for p in props if p["model"] in HALF and
                    max(abs(p["x"]-x),abs(p["z"]-z))<=52]
        assert len(structures)>=4, ("Sparse capture area",x,z)
        if (x,z)==SQUARE: assert sum(p["model"] in TOWERS for p in structures)>=8
    assert wheel[roads].all(), ("Blocked carriageway",np.argwhere(roads&~wheel)[:8])
    for open_cells in (foot,wheel):
        connected=label(open_cells)[0]
        main=connected[BASES[0][1]-13,BASES[0][0]-10]
        assert main
        # A town centre stays clear for several squads. A street post moves to the
        # nearest open ground within 8 m, as TownBlocks does when the game loads.
        for x,z in OBJECTIVES:
            area,u,v=inset(connected,x,z,8)
            far=np.hypot(u+.5,v+.5)
            clear=(area[far<=7]==main).all() if (x,z) in TOWNS else (area[far<=8]==main).any()
            assert clear, ("Blocked approach",x,z)
        for x,z in BASES:
            a=x+(-10 if x<W/2 else 10)
            spur=roads[:z-13,a] if z<H/2 else roads[z+13:,a]
            assert spur.all(), ("Broken convoy spur",x,z)
        if open_cells is foot:
            misses=[(x,z) for x,z in doors if connected[z,x]!=main]
            assert not misses, ("Inaccessible front steps",misses)
    print(int(roads.sum()),"connected road cells,",len(doors),"front steps,",len(OBJECTIVES),"clear objectives")
    return foot


def footprint(x,z,yaw,w,l):
    c,s=cos(radians(yaw)),sin(radians(yaw))
    return [(x+c*u+s*v,z-s*u+c*v) for u,v in ((-w,-l),(w,-l),(w,l),(-w,l))]


def service_walk(start,foot,roads):
    # A back court's nearest street can be on the other side of a row of shops.
    # Walk out through its actual openings, then straighten the paving between bends.
    queue=deque([start])
    previous={start:None}
    while queue:
        x,z=queue.popleft()
        if roads[z,x]: break
        for cell in ((x+1,z),(x-1,z),(x,z+1),(x,z-1)):
            u,v=cell
            if cell not in previous and 0<=u<W and 0<=v<H and foot[v,u]:
                previous[cell]=(x,z)
                queue.append(cell)
    else:
        raise ValueError(f"No street from {start}")
    line=[(x,z)]
    while line[-1]!=start:
        line.append(previous[line[-1]])
    result=[np.array(start)+.5]
    while len(line)>1:
        for i,cell in enumerate(line[:-1]):
            end=np.array(cell)+.5
            u,v=np.linspace(result[-1],end,2*len(line)).astype(int).T
            if foot[v,u].all(): break
        result.append(end)
        line=line[:i+1]
    return result


def paving(n,lots,foot,roads):
    # Draw below the texture's pixel pitch to keep a rail, road stripe and
    # turnout distinct even on streets diagonal to the metre grid.
    k=n*2/SPAN
    layer=Image.new("RGBA",(n*2,n*2))
    pen=ImageDraw.Draw(layer)

    def xy(points):
        return list(map(tuple,(np.asarray(points)*(1,-1)+(32,NORTH))*k))
    def line(points,tone,width):
        pen.line(xy(points),tone,max(1,round(width*k)),"curve")
    def rect(x,z,w,l,yaw,tone):
        pen.polygon(xy(footprint(x,z,yaw,w,l)),tone)
    def circle(x,z,r,tone):
        pen.circle(((x+32)*k,(NORTH-z)*k),r*k,outline=tone,width=2)

    # Grey stockyards and the slag-stained strip between the sorting tracks.
    for x,z,w,l,yaw in [(845,303,94,41,0),(786,251,58,16,0),(373,258,47,21,0),
                       (399,340,25,22,2),(516,357,36,17,16)]:
        rect(x,z,w,l,yaw,"#897f70")
    for x,z in TOWNS:
        r=49 if (x,z)==SQUARE else 25
        rect(x,z,r,r,0,"#a4a091" if (x,z)==SQUARE else "#989485")
    # Brick station forecourts on one diagonal. The other pair are grass courts
    # with a worn diagonal shortcut between the apartment doors and the crossing.
    for s in (-1,1):
        x,z=640-16*s,512+16*s
        rect(x,z,9.5,9.4,0,"#77685f")
        rect(x,z,9.1,9,0,"#997866")
        for u in (-6,0,6):
            rect(x+u,z,.21,9,0,"#c0ad92")
        line([(x-9,z),(x+9,z)],"#c0ad92",.38)
        x=640+17*s
        rect(x,z,8.9,8.5,0,"#807b6b")
        rect(x,z,8.5,8.1,0,(0,0,0,0))
        line([(x-9,z-9),(x+9,z+9)],"#b3a78d",2.4)
        for a,b in [(x,512+27*s),(640-17*s,512+27*s)]:
            line([(a-11,b),(a+11,b)],"#776958",.34)
    for u,v in SQUARE_TREES:
        rect(640+u,512+v,1.12,1.23,0,"#6e6a5a")
        rect(640+u,512+v,.92,1.03,0,(0,0,0,0))
    for x,z in BASES:
        rect(x,z,17,15,0,"#928b7c")
        for u in (-15,12):
            for v in (-8,-4,0,4,8):
                line([(x+u,z+v),(x+u+3,z+v)],"#c9b485",.25)
    for x,z in SITES: rect(x,z,6,6,0,"#a19c8e")
    paths=[]
    gravel=[(width,path(nodes)) for width,nodes in TRAILS]
    rows=list(street_rows())
    kerb=cKDTree(np.concatenate([p[::4] for _,p,_ in rows]))
    for p in lots:
        x,z,yaw,name=p["x"],p["z"],p["yaw"],p["model"]
        w,l=HALF.get(name,(p["radius"],p["radius"]))
        cargo=name in ("Hangar","GoodsHall","LoomWorks","Stores","MachineShop")
        if name=="Landmark":
            kind=p["variety"]
            if kind in ("PanelVan","Saloon","BusShelter"):
                stop=kind=="BusShelter"
                bay=yaw if stop else yaw-90
                c,s=cos(radians(bay)),sin(radians(bay))
                rect(x,z,4,1.94,bay,"#9f9b8c" if stop else "#767676")
                distance_to_lane,index=kerb.query((x,z))
                if distance_to_lane<11:
                    line([(x,z),kerb.data[index]],"#948f82" if stop else "#767676",7.3)
                for side in (-3.26,3.26):
                    line([(x+c*side+s*v,z-s*side+c*v) for v in (-1.47,1.47)],"#d2b778" if stop else "#c1bba2",.22)
            continue
        soft=name in ("Farm","Mill","Lodge","Tenement","Inn","Barn","Bakery","Smithy","Creamery")
        edge=.48 if soft and not p.get("fallen") else 1.8
        rect(x,z,w+edge,l+edge-.05,yaw,"#867f73" if cargo else "#a39f93")
        c,s=cos(radians(yaw)),sin(radians(yaw))
        door=np.array([x-s*l,z-c*l])
        distance_to_lane,edge=kerb.query(door)
        target=kerb.data[edge]
        step=(int(x-s*(p["radius"]+1.2)),int(z-c*(p["radius"]+1.2)))
        detour=(target-door)@(-s,-c)<0 or distance_to_lane>18
        route=[door]+service_walk(step,foot,roads) if detour else [door,target]
        if not p.get("fallen"):
            paths.extend(np.linspace(a,b,max(2,round(4*np.linalg.norm(b-a)))) for a,b in zip(route,route[1:]))
        if soft and not p.get("fallen"):
            gravel.append((1.2,np.concatenate([np.linspace(a,b,max(2,round(4*np.linalg.norm(b-a)))) for a,b in zip(route,route[1:])])))
        elif detour:
            line(route,"#948e7f",3.3 if cargo else 1.94)
        else:
            line(route,"#959181",5.6 if cargo else 2.4)
        if cargo or name in TOWERS:
            for side in (-1,1):
                u=side*(w-.6)
                line([(x+c*u-s*v,z-s*u-c*v) for v in (l+.6,l+4.6)],"#ccb681",.24)
    for (a,b),length,crop in beds():
        rect(a,b,length*.5,.68,GARDEN_YAW,"#554938")
        rect(a,b,length*.5-.14,.56,GARDEN_YAW,BED_COLOURS[crop])
        line(footprint(a,b,GARDEN_YAW,length*.48,0)[:2],"#342e1f",.19)
        if crop=="G":
            for j in range(1,2*length):
                plant=garden(j*.5-length*.5,(-1)**j*.32,a,b)
                pen.circle(xy([plant])[0],.28*k,"#788443" if j%3 else "#697537")

    # A worn five-a-side pitch, and the red hardcourt in the hillside estate.
    white="#dad6ba"
    for (x,z),w,l,tone in [(PITCH,14,23,"#728051"),(COURT,6,12,"#aa7257")]:
        rect(x,z,w+2,l+3,0,tone)
        corners=footprint(x,z,0,w,l)
        line(corners+corners[:1],white,.22)
        line([(x-w,z),(x+w,z)],white,.22)
        if (x,z)==PITCH:
            circle(x,z,4,white)
            for v in (-1,1):
                line([(x+u,z+v*(l-t)) for u,t in [(-8,0),(-8,7),(8,7),(8,0)]],white,.24)
                line([(x-2,z+v*(l+1)),(x+2,z+v*(l+1))],"#485140",.65)
        else:
            line([(x,z-6),(x,z+6)],white,.17)
            for v in (-1,1):
                line([(x-5,z+v*6),(x+5,z+v*6)],white,.17)
                line([(x+v*5,z-l),(x+v*5,z+l)],white,.17)

    # Cast kerbs first across the full network, then the continuous carriageway.
    for w,p,normal in rows:
        line(p,"#aba99c",w+2*PAVEMENT if w>=6 else w+1.92)
        inner=np.hypot(*(p-SQUARE).T)<196
        for a,b in np.flatnonzero(np.diff(np.r_[False,inner,False])).reshape(-1,2):
            if b-a>1: line(p[a:b],"#a4a094",w+(5.25 if w>6.5 else 2*PAVEMENT))
    for w,p,normal in rows: line(p,"#424545",w+.53)
    for w,p,normal in rows: line(p,"#626566" if w>=6 else "#737472",w)

    nodes=Counter(q for _,route in ROADS for q in route)
    crossings=cKDTree([p for p,count in nodes.items() if count>1])
    for w,p,normal in rows:
        if w<5: continue
        distance_to_cut=crossings.query(p)[0]
        runs=np.flatnonzero(np.diff(np.r_[False,distance_to_cut>6,False])).reshape(-1,2)
        for a,b in runs:
            if b-a<24: continue
            if w>6:
                for side in (-1,1):
                    line(p[a:b]+normal[a:b]*(w/2-.43)*side,"#c5c5af",.15)
            for i in range(a+6,b-13,39):
                line(p[i:i+14],"#d3a454" if w>=8 else "#c9c5b1",.27 if w>=8 else .19)
        # Zebra crossings square to the actual tangent, plus a setback stop bar.
        for x,z in TOWNS:
            gaps=np.hypot(*(p-(x,z)).T)
            middle=gaps.argmin()
            if gaps[middle]>2: continue
            for sign in (-1,1):
                j=middle+sign*47
                if not 0<=j<len(p): continue
                side=normal[j]*sign
                along=side[::-1]*(1,-1)
                for t in np.arange(.5,w-.24,.87):
                    centre=p[j]+side*(t-w/2)
                    line([centre-along*1.44,centre+along*1.44],white,.47)
                at=p[j]+along*2.8
                line([at+side*.38,at+side*(w/2-.3)],white,.38)
                if w>=8:
                    turn=at+along*8+side*w*.25
                    line([turn+along*2,turn-along],white,.37)
                    line([turn+side*.69,turn-along,turn-side*.69],white,.28)

    # Faded loading bays and a hatched keep-clear apron at the rail crossing.
    for x in (*range(739,836,6),*range(863,938,6)):
        line([(x,262),(x,270),(x+5,270),(x+5,262)],"#b4a489",.18)
    for i in range(8):
        x=851+2*i
        line([(x,271),(x+5,265)],"#d1a557",.44)
    # Oxidised ballast, dark ties and narrow steel rail heads. Replace sleepers
    # with flat crossing panels at road level so traffic can pass over the tracks.
    lane=ground.roadmask(SPAN,ROADS)[0]
    for route in RAILS: line(path(route),"#817567",3.9)
    for route in RAILS:
        p=path(route)
        normal=bearings(p)
        line(p,"#6e6963",2.85)
        for pt,side in zip(p[::4],normal[::4]):
            a,b=pt
            if not -31<a<W+31: continue
            if lane.getpixel((int(a+32),int(NORTH-b))):
                line([pt-side*1.97,pt+side*1.97],"#86847c",.76)
            else:
                line([pt-side*1.28,pt+side*1.28],"#4a4036",.25)
        for sign in (-1,1):
            edge=p+normal*(.73*sign)
            line(edge,"#47362b",.3)
            line(edge,"#b8b7ac",.14)
    return layer.resize((n,n),Image.Resampling.LANCZOS),gravel,paths


def bearings_near(lots,rows):
    """Concrete is cast square to the house it serves. Off the fields, the dial holds the nearest one's
    bearing, four times over: a yard looks the same after a quarter turn."""
    n=len(rows)
    points=np.stack(np.meshgrid(np.arange(n)*2-31,NORTH-1-np.arange(n)*2),axis=-1)
    houses=[(center,atan2(side[1],side[0])) for fallen in (False,True)
            for center,side,*_ in ground.frontages(lots,HALF,fallen)]
    gap,j=cKDTree([center for center,_ in houses]).query(points)
    turn=4*np.array([angle for _,angle in houses])[j]
    empty=(gap<40)&(rows==.5).all(axis=-1)
    rows[empty,1:]=np.stack([np.cos(turn),np.sin(turn)],axis=-1)[empty]/2+.5


def track_map(rows,rails=RAILS):
    """Rail bed and sleepers, or off the railway, the turn across the drill rows and the lie of the yards."""
    # The bends are wide, so two metres a texel keeps the rails within a centimetre.
    n=SPAN//2
    points=np.stack(np.meshgrid(np.arange(n)*2-31,NORTH-1-np.arange(n)*2),axis=-1).reshape(-1,2)
    gap=np.full(n*n,12.)
    owner=np.zeros(n*n,int)
    across,turn=np.zeros(n*n),np.zeros(n*n)
    for i,nodes in enumerate(rails,1):
        p=path(nodes)
        along=np.r_[0,np.cumsum(np.linalg.norm(np.diff(p,axis=0),axis=1))]
        ahead=np.gradient(p,axis=0)
        ahead/=np.linalg.norm(ahead,axis=1)[:,None]
        d,j=cKDTree(p).query(points,distance_upper_bound=12)
        # A siding never cuts into the bed of the line it leaves.
        take=np.flatnonzero((d<gap)&(gap>2.7))
        gap[take],owner[take],j=d[take],i,j[take]
        off=points[take]-p[j]
        across[take]=off[:,1]*ahead[j,0]-off[:,0]*ahead[j,1]
        turn[take]=(along[j]+(off*ahead[j]).sum(1))*np.pi/8
    # It ends a texel short instead, or the two would blend into curled rails.
    line=np.where(gap<1.4,owner,0).reshape(n,n)
    first=np.full((n,n),len(rails)+1)
    for i in range(len(rails),0,-1): first[maximum_filter(line==i,3)]=i
    gap[first.ravel()<owner]=12
    tracks=saturate(np.stack([(4.95-gap)/8,across/4+.5,np.cos(turn)/2+.5,np.sin(turn)/2+.5],axis=-1)).reshape(n,n,4)
    # Reserve red zero for fields. Bias the whole rail bed by one byte, including
    # the zeroes between sidings that still contribute to bilinear rail samples.
    rgba=np.rint(tracks*255)
    railway=maximum_filter(rgba[:,:,0],3)>0
    rgba[railway,0]+=1
    rgba[~railway,1:]=np.rint(rows[~railway]*255)
    assert np.array_equal(np.maximum(rgba[:,:,0]-1,0),np.rint(tracks[:,:,0]*255))
    # Two conflicting directions cancel the dial and pinch the rows together.
    worked=~railway & (abs(rows[:,:,0]-.5)>.04)
    assert np.all(np.linalg.norm(rows[worked,1:]-.5,axis=1)>.35)
    return image(rgba)


def street_surface():
    save(image(np.rint(ground.street_map(ROADS,TOWNS)*255)),OUT/"FoundryStreets.png")
    save(image(255*ground.tyre_marks(ROADS,(W,H))+.5),OUT/"FoundryTraffic.png")

    # Cracked patches of road tar. Use a periodic domain so even a long straight
    # avenue can be sampled at centimetre scale without an atlas seam.
    n=1024
    rng=np.random.default_rng(552)
    def patch(k):
        return noise(rng,n,n,k)
    uv=np.indices((n,n),dtype="f")
    for axis in uv:
        axis+=13*patch(17)+4*patch(39)+2.4*patch(97)+1.4*patch(255)+.94*patch(535)
    wear=patch(5)+.52*patch(13)+.23*patch(66)
    mat=128+10*wear+9*patch(18)+7*patch(88)+11*patch(335)
    for count,scale in ((51,1.0),(307,.66)):
        cells=cKDTree(rng.uniform(0,n,(count,2)),boxsize=n)
        a,b=cells.query(uv.T,k=2)[0].T
        depth=saturate(1.7*wear+scale-.88+.44*patch(167))
        mat+=depth*(18*np.exp(-((b-a-6*scale)/(2*scale))**2)-101*np.exp(-((b-a)/(3*scale))**2))
    save(image(mat),OUT/"FoundryAsphalt.png")


def meadow(alt,slope,basin,grain,weather,wash,patch,soot,groves,laid=0):
    """Colour, cinders, bare rock and light of the open ground, from its landform.
    `laid` is the share of earth people spread and turfed: it bears grass up to 1 in 1.5, where soil begins to slip."""
    # The damp hollows keep their darker green. Coarser outcrops and the
    # yellowed exposed grass above the old pit follow the surveyed contours.
    dry=saturate(.34+.4*patch(13)+.14*wash+.135*weather-.22*basin+.012*(alt-17))
    tint=rgb("59654f")+(rgb("9b997d")-rgb("59654f"))*dry[:,:,None]
    # Bed of cinders around the sidings, weathered red iron in the old mills.
    scrap=saturate((soot+.16*wash+.14*weather-.16)*1.3)*saturate(soot*5)
    tint+=(rgb("8e725b")-tint)*scrap[:,:,None]
    tint+=(rgb("605e58")-tint)*saturate(soot*1.8-1+.19*grain)[:,:,None]
    # Denser, shaded turf below the planted belts, dull straw on the open flanks.
    tint+=(rgb("475442")-tint)*(groves*.74)[:,:,None]
    strata=np.sin(alt*4.1+weather+.78*grain)
    rock=saturate((slope-.22-.45*laid)*4+.24*wash+.2*weather+.12*grain)
    tint+=(rgb("817c74")-tint)*rock[:,:,None]
    return tint,scrap,rock,1+.034*wash+.048*weather+.063*grain-.078*basin+rock*.115*strata


def runs(free,heading,unit):
    """The ground a tractor would work: straight runs of 45 m along the rows, three passes of 6 m wide.
    What is left over beside a wood or a bend of the road stays meadow, and so does a scrap under a quarter of a hectare."""
    def turned(mask,angle):
        return np.asarray(Image.fromarray(mask.astype("u1")*255).rotate(angle,expand=True))>127
    # Rows run up and down in the turned picture.
    lie=turned(np.pad(free,2),heading)
    window=[max(1,round(size*unit)) for size in (45,18)]
    clear=lie
    for axis,size in enumerate(window): clear=minimum_filter1d(clear.astype("u1"),size,axis=axis,mode="constant")
    # An even window sits half a texel off its middle. Mirror it on the way back or the field would creep.
    for axis,size in enumerate(window): clear=maximum_filter1d(clear,size,axis=axis,mode="constant",origin=-1 if size%2==0 else 0)
    back=turned(clear>0,-heading)
    top,left=((np.array(back.shape)-np.array(free.shape))//2)
    worked=back[top:top+free.shape[0],left:left+free.shape[1]] & free
    part,count=label(worked)
    area=np.bincount(part.ravel(),minlength=count+1)/unit**2
    area[0]=0
    return area[part]>=2500


def farmland(tint,span,blocked,grain,weather,wash):
    """Paint both sides of the map edge in the same survey coordinates."""
    n=len(tint)
    unit=n/span
    def xy(points):
        return (np.asarray(points)*(1,-1)+((span-W)/2,(span+H)/2))*unit
    x=(np.arange(n,dtype="f")[None,:]+.5)/unit+(W-span)/2
    z=(span+H)/2-(np.arange(n,dtype="f")[:,None]+.5)/unit
    palette={k:rgb(t) for k,t in zip("PSHG",("5e5148","9b8f6d","85865f","706b50"))}
    rng=np.random.default_rng(151)
    # Keep the dials turning under the grassy margins for bilinear filtering.
    if span==SPAN:
        rows=np.zeros((n,n,3),"f")
        pasture=np.zeros((n,n),bool)
    for heading,bow,crops,corners in FIELDS:
        points=xy(corners).astype(int)
        left,top=points.min(0).clip(0,n)
        right,bottom=(points.max(0)+1).clip(0,n)
        if left>=right or top>=bottom: continue
        cut=np.s_[top:bottom,left:right]
        mask=Image.new("L",(right-left,bottom-top))
        ImageDraw.Draw(mask).polygon(list(map(tuple,points-(left,top))),1)
        inside=np.asarray(mask).astype(bool)
        s,c=sin(radians(heading)),cos(radians(heading))
        u,v=x[:,left:right],z[top:bottom]
        across=u*c-v*s+bow*np.sin((u*s+v*c)/48)
        # The strip widths do not depend on the resolution or the visible crop.
        extent=np.asarray(corners)@(c,-s)
        widths=rng.uniform(.56,1.44,len(crops))
        ends=extent.min()+np.ptp(extent)*np.r_[0,widths.cumsum()]/widths.sum()
        index=np.searchsorted(ends[1:-1],across)
        # Every strip has to be worth the trip by itself. The headland then runs round them all together.
        free=np.zeros_like(inside)
        for strip in range(len(crops)): free|=runs(inside & ~blocked[cut] & (index==strip),heading,unit)
        free=binary_closing(np.pad(free,8),iterations=max(1,round(unit)))[8:-8,8:-8]
        edge=distance_transform_edt(np.pad(free,1))[1:-1,1:-1].astype("f")/unit
        local=across-ends[index]
        margin=np.minimum(local,ends[index+1]-across)
        fray=.56*weather[cut]+.39*grain[cut]
        boundary=np.minimum(edge-2.4+.54*wash[cut],margin-.46)+fray
        alpha=ease(boundary/1.15)
        head=ease((edge-4.2+fray)/1.6)
        kind=np.array(list(crops))[index]
        worked=(kind=="P") | (kind=="S")
        # Combine swaths belong to stubble. Wheel runs have surveyed entrances below.
        width=rng.uniform(4.6,7.8,len(crops))[index]
        run=local/width
        swath=np.sin(np.pi*run)+.45*np.sin(2*np.pi*run)
        ridge=np.cos(2*np.pi*run)
        band=.054*swath+.028*ridge
        if span==SPAN: band+=.034*np.sin(across*4.1+heading)
        light=1+.072*wash[cut]+.043*weather[cut]+rng.uniform(-.075,.075,len(crops))[index]
        light+=(kind=="S")*band*head
        colour=np.array([palette[k] for k in crops])[index]
        colour+=rng.uniform(-1,1,len(crops))[index,None]*(5,3,-4)
        paint=colour*light[:,:,None]
        patch=tint[cut]
        # By October the ungrazed grass between the strips has gone to straw.
        patch+=(rgb("78735a")-patch)*(.55*ease(edge/3+.4*fray))[:,:,None]
        patch+=(paint-patch)*(alpha*np.where(worked,.91,.8))[:,:,None]
        if span==SPAN:
            pasture[cut]|=inside & ~worked
            phase=across*np.pi/8
            row=rows[cut]
            row[inside,0]=((.5-(kind=="S"))*worked*alpha*(.45+.55*head))[inside]
            row[inside,1]=np.cos(phase[inside])*.5
            row[inside,2]=np.sin(phase[inside])*.5

    # The thorn bank is still visible past the brush draw distance. Carry
    # the same verges on between the strips on the far side of the border.
    bank=Image.new("L",(n,n))
    pen=ImageDraw.Draw(bank)
    for run in banks():
        pen.line(list(map(tuple,xy(run))),255,max(1,round(2.4*unit)))
    for nodes in [[(-9,218),(-64,225)],[(751,1029),(753,1135)],[(522,1035),(520,1145)],
                  [(1297,728),(1410,728)],[(938,-66),(924,-151)],[(-34,785),(-157,798)]]:
        pen.line(list(map(tuple,xy(nodes))),255,max(1,round(2.4*unit)))
    hedge=np.asarray(bank.filter(ImageFilter.GaussianBlur(.69*unit)),dtype="f")/255
    tint+=(rgb("464b2b")-tint)*(hedge*(.83+.16*weather+.12*grain))[:,:,None]

    # A field entrance is just compacted soil, never a new road or a slab.
    tracks=Image.new("L",(n,n))
    pen=ImageDraw.Draw(tracks)
    for nodes in FARM_TRACKS:
        route=path(nodes)
        normal=bearings(route)
        pen.line(list(map(tuple,xy(route))),58,max(1,round(3.1*unit)))
        for side in (-.83,.83):
            pen.line(list(map(tuple,xy(route+side*normal))),255,max(1,round(.52*unit)))
    wear=np.asarray(tracks.filter(ImageFilter.GaussianBlur(.17*unit)),dtype="f")/255
    wear*=~blocked
    if span==SPAN:
        # Soil and cultivation follow the full run even where the tread fades.
        rows[:,:,0]*=1-saturate(3*wear)
    # A pair of ruts peters out as the wheels leave the hard approach.
    for nodes in FARM_TRACKS:
        for a,b in (nodes[0],nodes[-1]):
            i,j=np.where(abs(z[:,0]-b)<6)[0],np.where(abs(x[0]-a)<6)[0]
            wear[np.ix_(i,j)]*=ease(np.hypot(x[:,j]-a,z[i]-b)/6)
    tint+=(rgb("918571")-tint)*saturate(wear*(1.23+.41*grain+.33*weather))[:,:,None]
    if span==SPAN:
        return np.stack([np.asarray(Image.fromarray(channel).resize((SPAN//2,)*2,Image.Resampling.BILINEAR))
                         for channel in rows.transpose(2,0,1)],axis=-1)+.5,pasture,wear


def tussocks(props,pasture,wear,blocked,basin,weather,grain,shade):
    """Only the standing clumps need geometry. The turf between them is the ground scan."""
    n=len(pasture)
    unit=n/SPAN
    edge=Image.new("L",(n,n))
    pen=ImageDraw.Draw(edge)
    for p in props:
        at=((p["x"]+32)*unit,(NORTH-p["z"])*unit)
        if p["model"]=="SplitRail": pen.circle(at,2.6*unit,255)
        elif p["model"].startswith(TREES): pen.circle(at,4*unit,255)
    rough=np.asarray(edge.filter(ImageFilter.GaussianBlur(.65*unit)),dtype="f")/255
    # Natural England TIN088: tussocks across 20–30% of the pasture.
    # The higher banks of damp hollows are also left long by the mower.
    score=weather+.55*grain
    cut=np.quantile(score[pasture & ~blocked],.75)
    rough=np.maximum(rough,pasture*ease(basin))
    thick=ease((score-cut+.3)/.6+rough*2)*(pasture | (rough>.2))*(~blocked)*(1-wear)
    shade*=1-.16*thick

    # Three crowns per half-patch. Test the quantised roots against wear.
    rng=np.random.default_rng(497)
    pitch=(3/5)**.5
    x,z=np.meshgrid(np.arange(pitch/2,W,pitch,dtype="f"),np.arange(pitch/2,H,pitch,dtype="f"))
    for axis,limit in ((x,W),(z,H)):
        axis+=(rng.random(axis.shape,dtype="f")-.5)*pitch
        np.clip(axis,0,limit-1/32,out=axis)
        axis[:]=np.floor(axis*32)/32
    i,j=((NORTH-z)*unit).astype(int),((x+32)*unit).astype(int)
    cover=thick[i,j]
    keep=cover>rng.random(x.shape,dtype="f")
    x,z,i,j,cover=(a[keep] for a in (x,z,i,j,cover))
    height=np.rint(25+20*cover*rng.random(len(x))).astype('u1')
    # Thistles in groups on the longer margins. Small fieldstones collect
    # where a plough has turned outwards against a fence or tree.
    height[(weather[i,j]>.85) & (rng.random(len(x))<1/3)]|=64
    stones=(rough[i,j]>.6) & (rng.random(len(x))<.006)
    height[stones]=128+10
    # Each grass mesh now carries six sprays. Stones are independent of mowing.
    keep=stones | (rng.random(len(x))<.5)
    x,z,height=x[keep],z[keep],height[keep]
    roots=np.empty(len(x),dtype=[("x","<u2"),("z","<u2"),("plant","u1")])
    roots["x"],roots["z"],roots["plant"]=x*32,z*32,height
    assert (x<W).all() and (z<H).all() and (wear[i,j]<1).all() and (height&63).max()<=45
    with output(OUT/"FoundrySward.bytes") as file: roots.tofile(file)


def country(alt,slope,basin,past,lane,rail,patch):
    grain=patch(1133)
    weather=patch(283)+.57*patch(581)
    wash=patch(58)+.48*patch(133)
    # Woods on the rising ground, since no single tree is drawn out here.
    woods=ease(1.3*patch(11)+.8*patch(27)+.6*patch(71)-.1)*ease((past-50)/140)
    tint,_,rock,light=meadow(alt,slope,basin,grain,weather,wash,patch,ease(1+rail/14),woods)
    farmland(tint,ground.VISTA,(lane>-2)|(rail>-6)|(woods>.4)|(slope>.19)|(rock>0),grain,weather,wash)
    light*=1-woods*(.1+.12*weather)
    tint+=(rgb("7a7a74")-tint)*saturate(.5+lane/2.75)[:,:,None]
    return tint*light[:,:,None]


def footpaths(n,paths):
    """How far a gravel path reaches past each texel. It falls .8 a metre and is .65 at the path's
    edge, so a coarse picture still draws a straight edge there."""
    unit=n/SPAN
    strip=Image.new("L",(n,n))
    pen=ImageDraw.Draw(strip)
    for width,p in paths:
        pen.line([((u+32)*unit,(NORTH-v)*unit) for u,v in p],255,round((width+3)*unit),"curve")
    z,x=np.nonzero(strip)
    d,j=cKDTree(np.concatenate([p for _,p in paths])).query(np.c_[(x+.5)/unit-32,NORTH-(z+.5)/unit])
    half=np.concatenate([np.full(len(p),width/2,"f") for width,p in paths])
    walk=np.zeros((n,n),"f")
    walk[z,x]=saturate(.65+.8*(half[j]-d))
    return walk


def surface(h,laid,props,rail,paving_map,paths):
    n=paving_map.width
    unit=n/SPAN
    rng=np.random.default_rng(2984)
    def patch(k):
        return noise(rng,n,n,k)
    def mask(layer,blur=0):
        if blur: layer=layer.filter(ImageFilter.GaussianBlur(unit*blur))
        return np.asarray(layer,dtype="f")/255

    lanes,ruts=ground.roadmask(n,ROADS,verge=True)
    paved=mask(paving_map.getchannel("A"))
    lane=mask(lanes,.21)
    rut=mask(ruts,.15)
    alt,slope,basin=ground.landform(h,n)
    grain=patch(2083)+.52*patch(1133)
    weather=patch(283)+.57*patch(581)
    wash=patch(58)+.48*patch(133)
    works=np.exp(-((X-380)/124)**2-((Z-287)/96)**2)
    yard=np.exp(-((X-865)/168)**2-((Z-292)/104)**2)
    soot=project(np.maximum(ease(1-rail/14),yard*.9+works*.7),n)
    leaf=np.zeros_like(h)
    for p in props:
        if p["model"].startswith(TREES): leaf[p["z"],p["x"]]=1
    groves=project(saturate(gaussian_filter(leaf,12)*120),n)
    # Keep the broad headland clear of ploughs, but leaf litter close to the trunks.
    under=groves*project(saturate(gaussian_filter(leaf,4)*47),n)
    tended=np.zeros(h.shape,"?")
    for p in props:
        if p["model"] in HALF: tended[p["z"],p["x"]]=True
    tended=project(np.maximum(laid,ease((GROUNDS-distance_transform_edt(~tended))/8)),n)
    tint,scrap,rock,shade=meadow(alt,slope,basin,grain,weather,wash,patch,soot,under,tended)
    litter=rgb("5c503c")+saturate(.44+.4*grain+.23*weather)[:,:,None]*rgb("302a1c")
    # It lies thick under the crowns and drifts out into the grass in patches.
    drift=ease(1.3*under-.36+.27*weather+.21*grain)*saturate(3*under)*(1-rock)
    tint+=(litter-tint)*(.9*drift)[:,:,None]
    del under,litter,drift
    yards=Image.new("L",(n,n))
    pen=ImageDraw.Draw(yards)
    for p in props:
        if p["model"]=="Tuft": continue
        if p["model"] in HALF:
            w,l=HALF[p["model"]]
            pen.polygon([((u+32)*unit,(NORTH-v)*unit) for u,v in
                         footprint(p["x"],p["z"],p["yaw"],w+4,l+4)],255)
            continue
        # The plough passes a trunk at the edge of its crown.
        radius=8 if p["model"]=="Stone" else 3 if p["model"].startswith(TREES) else max(1,p["radius"]+1)
        pen.circle(((p["x"]+32)*unit,(NORTH-p["z"])*unit),radius*unit,255)
    for a,b in BASES:
        pen.polygon([((u+32)*unit,(NORTH-v)*unit) for u,v in footprint(a,b,0,34,32)],255)
    walk=footpaths(n,paths)
    blocked=(np.asarray(yards)>0)|(paved>.03)|(walk>0)|(slope>.19)|(rock>0)|(scrap>.2)
    rows,pasture,wear=farmland(tint,SPAN,blocked,grain,weather,wash)
    tussocks(props,pasture,wear,blocked,basin,weather,grain,shade)
    # Only the plough leaves loose soil. Drilled stubble has settled and carries like turf.
    soft=np.repeat(np.repeat(rows[:,:,0]>.54,2,0),2,1)
    bearings_near(props,rows)
    save(track_map(rows),OUT/"FoundryTracks.png")
    del leaf,groves,soot,alt,slope,basin

    # Soften the torn edges, leaving the road paint legible in the wheel tracks.
    edge=mask(paving_map.getchannel("A"),1.7)
    fringe=saturate(edge-.7*paved+.31*weather+.19*grain)*saturate(edge*3)
    tint+=(rgb("988a71")-tint)*fringe[:,:,None]
    concrete=np.asarray(paving_map.convert("RGB"),dtype="f")
    worn=saturate(paved+(paved-edge)*.18+.13*grain+.17*weather)*saturate(4*paved)
    tint+=(concrete-tint)*worn[:,:,None]
    del concrete,edge
    shade+=worn*(.055*grain+.035*weather-.19*rut)
    # Sett joints in the plazas and larger expansion cuts in the freight aprons.
    x=(np.arange(n,dtype="f")[None,:]+.5)/unit-32
    z=NORTH-(np.arange(n,dtype="f")[:,None]+.5)/unit
    for (a,b),width,depth,tile in [(SQUARE,50,50,1.18),((845,300),93,40,5.2),((372,260),45,20,4.1)]:
        pick=np.ix_(abs(z[:,0]-b)<depth,abs(x[0]-a)<width)
        u,v=(x[:,pick[1][0]]-a)/tile,(z[pick[0][:,0]]-b)/tile
        offset=u+(.5*(np.floor(v)%2) if tile<2 else 0)
        joint=np.minimum(abs((offset+.5)%1-.5),abs((v+.5)%1-.5))
        stain=np.sin(13.13*np.floor(v)+5.67*np.floor(offset))
        shade[pick]+=(.04*stain-(.047 if tile<2 else .145)*ease(1-joint*tile*5))*worn[pick]*(1-lane[pick])
    gravel=saturate(rock+fringe*.54+.12*grain+scrap*.82)*(1-paved)
    gravel+=paved*saturate(.27+.15*weather+.12*grain-.18*lane+.17*rut)
    soil=saturate(np.maximum(worn,lane)+.48*fringe+.1*scrap)
    # The pitch is turf and weeds have taken the tracks. Neither is cast in slabs.
    def xy(points): return [((u+32)*unit,(NORTH-v)*unit) for u,v in points]
    grown=Image.new("L",(n,n))
    pen=ImageDraw.Draw(grown)
    for nodes in RAILS: pen.line(xy(path(nodes)),255,round(3.9*unit),"curve")
    # Crossings stay paved from kerb to kerb.
    for width,nodes in ROADS: pen.line(xy(path(nodes)),0,round((width+5.2)*unit),"curve")
    pen.polygon(xy(footprint(*PITCH,0,16,25)),255)
    for (a,b),length,_ in beds():
        pen.polygon(xy(footprint(a,b,GARDEN_YAW,length*.5+.31,.98)),255)
    soil*=1-.95*mask(grown,.15)
    # A path is gravel up to its edge. It ends at setts and pavement.
    laid=saturate(4*(walk-.65)+.5)*(1-paved)*(1-lane)
    tint+=(rgb("a89f8c")-tint)*laid[:,:,None]
    shade+=(1+.055*grain+.036*weather-shade)*laid
    gravel=np.maximum(gravel,walk)
    soil*=1-laid
    # Contact under eaves and ballast. Canopy shading has its own removable atlas.
    contact=Image.new("L",(n,n))
    pen=ImageDraw.Draw(contact)
    for p in props:
        name=p["model"]
        if name=="Tuft" or name.startswith(TREES+SHRUBS): continue
        a,b=p["x"],p["z"]
        if name in HALF:
            corners=footprint(a,b,p["yaw"],*HALF[name])
            pen.polygon([((u+32)*unit,(NORTH-v)*unit) for u,v in corners],255)
        else:
            pen.circle(((a+32)*unit,(NORTH-b)*unit),unit*max(p["radius"],p["size"]),208)
    shade*=1-.34*mask(contact,.25)-.08*mask(contact,1.3)
    atlas=image(tint*shade[:,:,None])
    atlas.putalpha(image(255*soil))
    ground.camp_wear(atlas,BASES,True)
    save(atlas,OUT/"FoundryGround.png")
    save(image(255*saturate(gravel)).resize((2048,2048),Image.Resampling.BOX),OUT/"FoundryCover.png")
    ground.far_cover(props,"FoundryCanopy.png",folder=OUT)
    paved=np.asarray(atlas.getchannel("A").resize((SPAN,SPAN),Image.Resampling.BOX))>127
    return [mask[NORTH-H:NORTH,32:32+W][::-1] for mask in (soft,paved)]


def bake():
    verge=distance(ROADS)
    rail=distance([(3.2,line) for line in RAILS])
    clear=easements(verge,rail)
    lots=buildings(clear)
    h,laid=relief(lots,verge,rail)
    growth=planting(lots,clear,verge,h)
    counts=Counter(p["model"] for p in growth)
    trees,shrubs=(sum(n for name,n in counts.items() if name.startswith(kinds)) for kinds in (TREES,SHRUBS))
    print(trees,"trees,",shrubs,"shrubs")
    props=lots+growth
    roads=ground.road_cells(ROADS)
    foot=passages(h,props,roads)
    paving_map,gravel,paths=paving(4096,lots,foot,roads)
    houses=list(ground.frontages(lots,HALF))
    paths.extend(path(nodes) for _,nodes in TRAILS)
    props.extend(ground.yard_clutter(houses,ground.wall_lines(lots,OUT),props,HALF,h,
                                     np.minimum(verge,rail),paths,BASES,32,urban=True))
    street_surface()
    soft,paved=surface(h,laid,props,rail,paving_map,gravel)
    ground.export("Foundry",BASES,TOWNS,props,SITES,h,OUT,roads=roads,soft=soft,paved=paved)
    check_survey(h,roads,props)
    ground.beyond("Foundry",h,outskirts,country,ROADS,[(3.2,line) for line in RAILS],BASES,OUT)


if __name__=="__main__":
    bake()
