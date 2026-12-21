"""Bake only Red Salt with .art-env/bin/python Art/red_salt.py."""
import json
from math import ceil, cos, hypot, radians, sin
from pathlib import Path
from random import Random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt, gaussian_filter
from scipy.spatial import cKDTree

import ground
from ground import H, NORTH, SPAN, W, path, project, saturate
from hud import FIELD as OUT, save
from paint import image, noise, rgb

X = np.arange(W+1,dtype="f")[None,:]
Z = np.arange(H+1,dtype="f")[:,None]
BASES = [(160,86),(1120,938)]
WELLS, QUARRY, MARKET, KILNS, GATE = TOWNS = [(284,266),(395,794),(640,512),(885,230),(996,758)]
SITES = [(427,366),(610,580),(853,658)]
MARKET_CORE = 57
MARKET_RADIUS = 150
FLANKS = [(158,936),(1134,80)]
APRON = 32

# Freight enters at the south and north gates. The caravan road climbs from
# well to well, meeting the quarry haulers on the pan's narrow strip of marl.
ROUTES = [
    (4.5,[(150,-48),(150,73)]), (4.5,[(1130,1072),(1130,951)]),
    (5.7,[(-45,40),(55,58),(150,73),(214,112),(259,183),(279,232),WELLS,
          (290,299),(362,339),(438,391),(509,402),(565,465),(599,505),(618,511),
          MARKET,(664,513),(682,518),(726,563),(771,622),(842,633),(915,684),
          (988,722),GATE,(1002,793),(1026,836),(1068,914),(1130,951),(1214,974),(1326,966)]),
    (5.3,[(217,1076),(267,952),(347,896),(390,832),QUARRY,(401,755),(455,681),
          (551,616),(606,563),(636,535),MARKET,(644,489),(677,450),(748,409),
          (826,346),(879,269),KILNS,(889,189),(943,119),(1023,72),(1084,-45)]),
    # South escarpment, cut through the dune sea and kilns' loading street.
    (4.6,[(214,112),(334,113),(454,166),(566,160),(678,213),(786,216),
          (854,230),KILNS,(918,230),(1011,204),(1122,227),(1195,210),(1326,137)]),
    (3.4,[(454,166),(477,99),(542,-52)]),
    (3.6,[(678,213),(681,292),(741,329),(826,346)]),
    (3.3,[(854,230),(851,210),(865,200),(889,189),(933,191),(962,209),(1011,204)]),
    (3.2,[(879,269),(916,263),(939,239),(957,215),(962,209)]),
    (3.5,[(918,230),(980,293),(988,363),(1034,414)]),
    # The northern post road bends around the excavation above Quarry.
    (4.6,[(-40,909),(87,846),(191,820),(284,803),(365,794),QUARRY,
          (431,794),(486,812),(617,831),(720,876),(816,858),(944,902),(1068,914)]),
    (3.5,[(816,858),(814,947),(759,1071)]),
    (3.4,[(617,831),(575,758),(542,693),(551,616)]),
    (3.6,[(365,794),(364,767),(401,755),(434,759),(454,781),(431,794)]),
    (3.2,[(365,794),(312,746),(289,679),(241,609)]),
    # Windward side of the salt lake. Stone walls and houses line the back
    # lane at the wells, with room to turn out onto the old coach road.
    (4.2,[(-45,228),(105,246),(187,255),(252,265),WELLS,(317,267),(381,273),
          (434,299),(438,391)]),
    (3.1,[(187,255),(215,281),(243,295),(290,299),(324,308),(362,339)]),
    (3.3,[(252,265),(246,231),(259,183)]),
    (4.1,[(55,58),(91,160),(105,246),(89,355),(157,445),(212,495),(241,609),
          (202,729),(191,820),(149,928),(124,1064)]),
    (3.5,[(-40,567),(69,536),(157,445),(231,379),(290,299)]),
    (3.6,[(241,609),(326,582),(413,515),(438,391)]),
    (3.3,[(326,582),(386,634),(455,681)]),
    # The gate takes traffic around the eastern mesa, with two lower passes.
    (4.2,[(842,633),(837,706),(905,749),(962,757),GATE,(1028,757),
          (1090,780),(1185,789),(1328,838)]),
    (3.4,[(962,757),(967,786),(1002,793),(1035,792),(1090,780)]),
    (3.2,[(988,722),(1032,727),(1028,757),(1035,792)]),
    (4.2,[(1214,974),(1195,870),(1185,789),(1201,686),(1129,591),(1061,533),
          (1034,414),(1080,314),(1122,227),(1132,127),(1211,-46)]),
    (3.2,[(988,722),(1041,650),(1129,591),(1218,508),(1322,489)]),
    (3.7,[(842,633),(875,522),(960,443),(1034,414)]),
    (3.3,[(826,346),(902,386),(960,443)]),
    # Exchange court, south arcades, and the miners' shortcut over the salt.
    (3.4,[(413,515),(519,551),(606,563)]),
    (3.7,[(599,505),(609,531),(636,535),(667,538),(682,518)]),
    (3.4,[(618,511),(621,490),(644,489),(670,493),(682,518)]),
    (3.3,[(677,450),(770,468),(875,522)]),
]

# The newer quarters follow the old lots. Keep the original frontage survey
# on ROUTES so extending a street never moves a house elsewhere on the map.
LANES = [
    # Salt Market: west caravan yards, north residences, east warehouses
    # and the dyers' lanes on the south side of the pan.
    (3.6,[(519,551),(524,522),(529,495),(560,488)]),
    (4.2,[(565,465),(560,488),(560,524),(570,559)]),
    (3.5,[(560,512),(581,511),(599,505)]),
    (3.3,[(562,538),(584,543),(598,541),(609,531)]),
    (3.7,[(635,569),(669,567),(694,562),(718,550)]),
    (3.2,[(636,535),(635,569)]),
    (3.4,[(667,538),(669,567)]),
    (4.2,[(682,518),(706,513),(732,514),(752,531),(748,567),(726,563)]),
    (3.8,[(732,514),(731,487),(731,458)]),
    (3.8,[(680,510),(692,500),(696,478),(697,453)]),
    (3.4,[(696,478),(731,487)]),
    (3.8,[(565,465),(595,465),(621,461),(640,452),(677,450)]),
    (3.3,[(621,490),(621,461)]),
    (3.2,[(584,492),(587,465)]),
    # West Wells: a lane between the two groves and a south farm road.
    (3.3,[(324,308),(339,289),(342,268),(335,240),(310,221),(272,211)]),
    (3.1,[(187,255),(209,234),(228,226),(246,231)]),
    # Quarry: workers' terraces on the hill, haulage below the quarry face.
    (3.4,[(322,797),(342,824),(362,828),(390,832)]),
    (3.4,[(431,794),(433,821),(427,847),(395,860),(376,863)]),
    (4.1,[(329,767),(341,743),(376,736),(408,736)]),
    # Kilns: weaving quarter and a loading loop behind the furnaces.
    (3.6,[(812,221),(812,247),(827,262),(855,262),(881,261)]),
    (4.2,[(889,189),(910,165),(943,169),(962,209)]),
    (3.6,[(921,230),(918,208),(915,186)]),
    # East Gate: freight bypass, south coach road and the customs yards.
    (4.2,[(924,753),(932,790),(963,816),(1011,811)]),
    (3.6,[(924,753),(936,724),(958,701)]),
    (3.4,[(1035,792),(1053,764),(1058,742),(1051,722),(1032,727)]),
]
ROADS = ROUTES + LANES

# Worn foot shortcuts between streets. Cell centres are relative to each flag.
# Keep them out of ROADS, which also defines truck lanes and no-build strips.
FOOTPATHS = [
    (WELLS,[(6,0),(21,18),(30,27),(32,27),(36,23),(40,23),(41,19),(47,9),(47,2)]),
    (WELLS,[(-50,-2),(-31,-5),(-15,-5),(-6,-15),(0,-19)]),
    (QUARRY,[(-48,-12),(-35,-11),(-24,-4),(-17,-4),(-11,-5),(-10,-9),(2,-13)]),
    (QUARRY,[(15,0),(21,5),(22,11),(23,19),(16,23),(17,30),(14,36),(14,48),(2,46),(0,45),(-7,50)]),
    (MARKET,[(-41,3),(-38,9),(-45,14),(-49,18),(-49,21),(-49,25),(-45,28),(-36,28),(-24,28),(-14,25),(-5,29)]),
    (MARKET,[(6,24),(13,23),(17,20),(22,20),(26,22),(36,18)]),
    (MARKET,[(-54,-30),(-43,-34),(-32,-47),(-23,-44),(-15,-38),(-4,-36),(1,-36),(5,-33)]),
    (KILNS,[(-43,0),(-42,13),(-33,9),(-32,5),(-18,3),(-9,4),(-5,9),(-12,20),(-11,25),(-14,30)]),
    (KILNS,[(0,17),(15,17),(22,16),(25,14),(31,13),(38,6),(42,7),(47,11)]),
    (GATE,[(-47,-1),(-41,2),(-41,10),(-47,16),(-35,37),(-25,33),(-18,27),(-12,20),(-4,21),(1,24)]),
    (GATE,[(-48,-2),(-52,-15),(-49,-24),(-44,-23),(-42,-19),(-31,-24),(-20,-18),(-6,-19),(-3,-16)]),
]


def ease(t):
    t=saturate(t)
    return t*t*(3-2*t)


def approaches():
    # Keep clear foot entries from both mustering aprons. The lanes bend for
    # vehicles, but people can cut straight across the salt and between houses.
    clear=Image.new("L",(W+1,H+1),255)
    for a,b in BASES:
        start=(a+6,b+5) if a<W/2 else (a-6,b-5)
        for town in TOWNS:
            ImageDraw.Draw(clear).line([start,town],0)
    return distance_transform_edt(clear)


def streets(walk,plans):
    # Each centre has real rooms on both sides of the junction. Architecture
    # names go into the survey directly. Keep the parent lot for yard painting.
    radii=dict(Farm=3.7,Mill=4,Barn=4.3,Hangar=6.6,Cistern=2.2,Ruin=3.2,Stores=1.7)
    # The level pad extends one metre past the yard. Include the corners
    # of halls that outgrow their parent lot without scaling the doorway.
    for name,p in plans.items():
        radii[name]=max(radii[p["lot"]],round(hypot(p["x"],p["z"])-1,1))
    landmarks=dict(SpiceStall=1.7,RugStall=1.7,SaltBench=1.4,ClockHall=3.5,Granary=3,
                   CourtWall=1.9,YardWall=3.6,KilnStack=1.8)
    props=[]
    def place(town,rows):
        for name,u,v,yaw in rows:
            x,z=town[0]+u,town[1]+v
            if name in landmarks:
                props.append(dict(model="Landmark",variety=name,x=x,z=z,yaw=yaw,radius=landmarks[name],size=1))
            else:
                props.append(dict(model=name,x=x,z=z,yaw=yaw,radius=radii[name],size=1))
    place(WELLS,[("Inn",-10,9,0),("Schoolhouse",10,-10,180),("Cistern",-18,8,0),
                 ("Cistern",-24,8,0),("Bakery",20,-9,180),("Farm",-19,-9,180)])
    place(QUARRY,[("Smithy",10,-10,-90),("Tenement",-10,10,90),("Ruin",-14,-9,180),
                  ("GoodsHall",22,-11,180),("Stores",13,8,0),("Stores",19,8,0)])
    # Keep the diagonal foot approaches between the four trading courts.
    # Low benches fit under the two skewed arcade rails. Leave the canopies
    # beside the arcades so their frames clear the shop awnings.
    place(MARKET,[
        ("GrandBazaar",-24,10,0),("SaltArcade",-10,16,5),("RugStall",-16,18,180),
        ("RugStall",-33,4,-90),("SpiceStall",-33,8,-90),("SpiceStall",-16,6,0),
        ("RugStall",-12,6,0),("SaltBench",-7,10,90),
        ("MerchantHouse",7,14,-90),("MerchantHouse",29,13,0),("SaltBench",34,9,90),
        ("SaltBench",5,8,90),("SaltBench",11,6,0),("RugStall",15,7,0),("SpiceStall",20,7,0),
        ("RugStall",25,7,0),("SpiceStall",17,11,-90),("RugStall",21,12,-90),
        ("SpiceStall",23,16,-90),("RugStall",11,21,135),("SpiceStall",14,18,-45),
        ("Caravanserai",25,-10,180),("SaltArcade",10,-16,185),("SaltBench",18,-5,180),
        ("RugStall",34,-4,90),("SpiceStall",16,-10,180),("RugStall",14,-6,180),
        ("SaltBench",7,-10,-90),("RugStall",16,-18,90),
        ("MerchantHouse",-7,-14,90),("SaltArcade",-31,-14,180),("SpiceStall",-37,-12,180),
        ("RugStall",-27,-8,180),("SpiceStall",-28,-20,0),("SpiceStall",-16,-18,-90),
        ("SpiceStall",-12,-20,180),("SaltBench",-17,-11,90),("SaltBench",-5,-8,-90),
        ("RugStall",-17,-7,180),("SpiceStall",-13,-6,180)])
    place(KILNS,[("Mill",-11,10,0),("Smithy",11,-10,180),("LoomWorks",-19,19,90),
                 ("Granary",10,13,0),("Granary",19,13,0),("Mill",-13,-9,180)])
    place(GATE,[("PostOffice",-10,10,0),("Tenement",10,-10,180),("ClockHall",20,-9,180),
                ("GoodsHall",-21,11,0),("Inn",21,9,0),("Stores",19,-17,180)])
    blocks=[(*MARKET,MARKET_CORE,38),(*QUARRY,50,24),(*KILNS,48,24),(*WELLS,45,24),(*GATE,46,24)]
    # Road houses, isolated dismantled sheds and the last stops before the pan.
    stops=[(214,112),(438,391),(157,445),(241,609),(551,616),(678,213),
           (826,346),(842,633),(1034,414),(1129,591),(1068,914),(816,858)]
    blocks.extend((x,z,28,4) for x,z in stops)
    lots=ground.frontages(ROUTES,SITES,BASES,blocks,props,lambda x,z:walk[z,x]<8)
    for model,x,z,yaw,r in lots:
        # Full-length freight sheds need a deeper lot than a house frontage.
        if model=="Hangar": model,r="Barn",radii["Barn"]
        # Leave a foot lane from the haul road between the mill and barn at the Smithy post.
        if model=="Mill" and (x-QUARRY[0],z-QUARRY[1])==(11,-21):
            z+=2
        if hypot(x-MARKET[0],z-MARKET[1])<MARKET_CORE+r:
            model="MerchantHouse" if model=="Barn" else "SaltArcade"
            r=radii[model]
        props.append(dict(model=model,x=x,z=z,yaw=yaw,radius=r,size=1))
    old_town=len(props)

    # West lodging court.
    place(MARKET,[
        ("Inn",-90,27,90),("MerchantHouse",-89,15,-80),("MerchantHouse",-89,4,-85),
        ("Bakery",-89,-8,-91),("SaltArcade",-70,10,1),("SaltArcade",-59,10,1),
        ("Drapers",-49,9,7),("MerchantHouse",-54,21,178),("MerchantHouse",-66,20,165),
        ("SaltArcade",-69,-8,-178),("SaltBench",-63,4,6),("Cistern",-98,-5,-90),
        ("Bakery",-63,39,-10),("SaltArcade",-56,57,-6),("MerchantHouse",-72,55,-7),
        ("GoodsHall",-90,55,-8),("Stores",-91,39,171),("Stores",-98,38,171),
        ("SaltArcade",-106,29,79),("MerchantHouse",-106,17,83),("MerchantHouse",-105,5,87),
        ("Drapers",-105,-6,80),("SpiceStall",-99,32,90),("RugStall",-99,23,90),
        ("SpiceStall",-98,18,90),("RugStall",-99,13,90),("SaltBench",-98,8,90),
        ("Ruin",-124,8,-93)])
    # North terraces.
    place(MARKET,[
        ("MerchantHouse",-14,58,-85),("MerchantHouse",6,66,2),("MerchantHouse",17,65,4),
        ("Bakery",48,62,13),("SaltArcade",60,62,20),("MerchantHouse",77,61,-60),
        ("Printworks",39,45,-170),("MerchantHouse",20,45,-86),("SaltArcade",3,32,88),
        ("SaltArcade",39,27,49),("Tenement",69,53,27),("SaltBench",46,46,-165),
        ("SpiceStall",54,43,0),("RugStall",59,42,0),("SaltBench",33,37,94),
        ("Cistern",8,51,-177)])
    # East warehouse yard.
    place(MARKET,[
        ("SaltArcade",77,10,1),("SaltArcade",88,11,-15),("MerchantHouse",100,18,-49),
        ("GoodsHall",125,24,103),("GoodsHall",126,40,86),("Smithy",116,61,40),
        ("Tenement",131,9,116),("MerchantHouse",106,28,-77),("Stores",97,10,-31),
        ("Stores",110,6,135),("Stores",92,18,-30),("MerchantHouse",63,-8,-171),
        ("Drapers",75,-8,-178),("SaltArcade",83,-13,-88),("MerchantHouse",81,-38,-90),
        ("MerchantHouse",69,-40,166),("Bakery",72,-19,-14),("MerchantHouse",100,-9,92),
        ("GoodsHall",102,-23,91),("GoodsHall",103,-40,92),("Cistern",64,-19,80),
        ("Smithy",47,-22,-100),("MerchantHouse",48,-33,-91),("Tenement",43,-50,-7),
        ("SaltArcade",32,-43,43),("Farm",112,-57,166),("Mill",120,-39,-16),
        ("Barn",130,-36,-19),("Barn",122,-59,164),("Ruin",91,-65,169)])
    # South dyers' yards.
    place(MARKET,[
        ("SaltArcade",-29,-34,-90),("RugStall",-25,-41,180),("SpiceStall",-30,-42,180),
        ("SaltBench",-18,-58,180),("Bakery",-38,-57,-176),("Tenement",-50,-57,-179),
        ("MerchantHouse",-60,-61,180),("GoodsHall",-69,-73,122),("Ruin",-83,-43,-104),
        ("SaltArcade",-6,-68,-157),("SaltArcade",7,-70,-170),("MerchantHouse",18,-71,-179),
        ("Drapers",-11,-42,90),("MerchantHouse",-37,-22,146),("SaltBench",-40,-32,84),
        ("Cistern",-12,-62,-152),("Stores",-60,-37,-96),("Stores",-63,-40,122)])
    # Water carriers and farmsteads.
    place(WELLS,[
        ("Creamery",40,-9,178),("Farm",42,-19,-60),("Farm",33,-28,-36),
        ("Barn",23,-35,-24),("Farm",15,-41,-18),("Mill",66,12,85),
        ("Bakery",65,25,70),("Farm",46,21,-118),("Cistern",38,20,-125),
        ("Cistern",31,19,-2),("Farm",-20,23,177),("Farm",-44,17,159),
        ("Farm",-55,-13,171),("Barn",-60,-27,22),("Farm",-74,-18,170),
        ("Barn",-57,-49,-177),("Farm",-68,-48,-158),("Cistern",-48,-31,-19),
        ("Farm",-78,19,-38),("Lodge",-38,51,-10),("Farm",-26,57,-124),
        ("Farm",-25,67,-125),("Barn",31,64,-23),("Farm",45,69,-20)])
    # Hill housing, ore sheds and old pits.
    place(QUARRY,[
        ("Tenement",-25,26,173),("Tenement",-36,26,174),("Tenement",-47,24,163),
        ("Inn",-58,13,122),("Tenement",-28,43,-7),("Tenement",-42,42,-7),
        ("Bakery",-56,41,-23),("Mill",17,54,-159),("Mill",26,49,-130),
        ("Printworks",28,34,-95),("Farm",28,22,-88),("Mill",29,12,-85),
        ("GoodsHall",49,24,91),("Smithy",47,37,84),("Barn",43,52,66),
        ("Ruin",-47,-45,33),("Ruin",-64,-53,-128),("GoodsHall",-45,-67,-167),
        ("Smithy",-30,-67,-178),("Barn",0,-66,180),("Stores",-37,-45,9),
        ("Stores",-34,-49,5),("Ruin",46,-19,-44),("Cistern",-13,-27,13)])
    # Weavers' row and brick yards.
    place(KILNS,[
        ("Tenement",-31,24,-173),("Tenement",-42,25,-174),("Tenement",-53,24,165),
        ("Drapers",-62,17,126),("Inn",-62,6,-14),("Bakery",-33,42,8),
        ("Farm",-46,43,2),("LoomWorks",-62,42,-22),("Farm",-82,13,-81),
        ("Mill",-82,-2,-98),("Mill",-44,-15,-90),("Barn",22,-24,-82),
        ("Granary",24,-34,-82),("Mill",42,-28,98),
        ("Smithy",54,-21,-36),("Mill",65,-18,-129),("GoodsHall",32,-54,180),
        ("GoodsHall",48,-52,155),("Mill",59,-42,147),("Stores",18,-51,52),
        ("Stores",23,-55,46),("Ruin",43,-75,173),("Barn",67,14,142),
        ("GoodsHall",63,35,-42)])
    # Customs houses and coach yards.
    place(GATE,[
        ("Tenement",64,43,12),("Tenement",53,44,10),("Drapers",41,44,6),
        ("Bakery",25,47,-164),("Farm",28,56,122),("Printworks",50,-6,162),
        ("Inn",70,-12,86),("MerchantHouse",69,-25,99),("Mill",61,-41,141),
        ("SaltArcade",61,22,-168),("GoodsHall",-80,-19,-109),("GoodsHall",-72,-34,-118),
        ("Inn",-59,-17,69),("Farm",-55,-26,61),("Barn",-39,-42,43),
        ("Smithy",-31,-35,-32),("Farm",-60,7,-7),("Barn",-70,39,-59),
        ("Farm",-55,54,-40),("Mill",-12,48,-172),("Stores",-46,-20,175),
        ("Stores",-48,-16,175),("Cistern",50,-18,-86)])
    # Keep the old building IDs. The exchange faces the north terraces,
    # the customs houses overlook the caravan road and the kilns flank the pan.
    place(MARKET,[("SaltExchange",-9,72,3),("DryingHall",32,-78,-176),("CustomsHouse",54,31,-44)])
    place(WELLS,[("CustomsHouse",11,65,-31)])
    place(GATE,[("CustomsHouse",-10,-60,144)])
    place(QUARRY,[("DryingHall",-31,59,-121)])
    place(KILNS,[("DryingHall",-31,57,-120)])
    # The well and school yards have low ends facing the side streets.
    place(WELLS,[
        ("CourtWall",-18,13,0),("SaltBench",-23,14,90),("YardWall",-30,13,-93),
        ("SaltBench",-39,25,7),("CourtWall",10,14,90),("CourtWall",16,19,180),
        ("SaltBench",18,7,1),("CourtWall",34,23,38),("SaltBench",44,10,-6),
        ("YardWall",21,-17,-90),("YardWall",15,-25,177),("SaltBench",26,-24,27),
        ("YardWall",34,-18,1),("KilnStack",12,-35,-11),("CourtWall",-13,-13,2),
        ("YardWall",-11,-25,15),("SaltBench",-20,-17,41),("KilnStack",-28,-14,5),
        ("YardWall",-29,-34,174)])
    # Break the long haul yards into staggered crossings.
    place(QUARRY,[
        ("CourtWall",-23,16,-90),("KilnStack",-17,19,0),("KilnStack",-35,11,90),
        ("KilnStack",-41,15,2),("SaltBench",-14,5,0),("KilnStack",16,19,0),
        ("CourtWall",21,14,90),("KilnStack",8,9,180),("KilnStack",21,26,90),
        ("KilnStack",14,31,0),("YardWall",20,37,179),("SaltBench",11,40,86),
        ("YardWall",21,-31,0),("SaltBench",19,-19,8),("YardWall",32,-17,91),
        ("KilnStack",36,-26,171),("KilnStack",40,-14,36),("YardWall",-12,-18,-3),
        ("SaltBench",-7,-8,88),("KilnStack",-22,-7,180),("YardWall",-39,-15,128)])
    # Keep the centre open. Give the four trading courts a second approach.
    place(MARKET,[
        ("CourtWall",-18,30,141),("SpiceStall",-25,26,-41),("YardWall",7,39,-135),
        ("KilnStack",20,23,-6),("CourtWall",22,35,5),("RugStall",13,46,35),
        ("KilnStack",32,33,-74),("YardWall",24,-28,-46),("KilnStack",30,-33,39),
        ("SpiceStall",40,-14,-69),("CourtWall",42,-29,-36),("YardWall",-1,-31,-5),
        ("SaltBench",-5,-38,18),("CourtWall",-24,-28,135),("SpiceStall",-34,-38,35),
        ("YardWall",-55,38,5),("CourtWall",-76,6,90),("KilnStack",-73,20,8),
        ("SaltBench",-69,34,-6),("KilnStack",69,-5,-4),("KilnStack",79,18,25),
        ("CourtWall",83,6,177)])
    # The brick courses form loading lanes between the mills and granaries.
    place(KILNS,[
        ("CourtWall",-9,22,85),("KilnStack",-19,9,90),("KilnStack",-31,14,0),
        ("YardWall",-45,17,85),("KilnStack",11,22,1),("KilnStack",17,20,92),
        ("CourtWall",9,7,179),("KilnStack",29,11,3),("KilnStack",28,21,90),
        ("KilnStack",34,22,4),("YardWall",16,27,175),("CourtWall",25,-16,-65),
        ("KilnStack",18,-11,89),("KilnStack",39,-22,-82),("KilnStack",37,-34,9),
        ("KilnStack",-15,-17,2),("YardWall",-22,-10,177),("KilnStack",-9,-16,92),
        ("KilnStack",-19,-24,92)])
    # Screen the post road and the coach yard from different directions.
    place(GATE,[
        ("CourtWall",-16,20,180),("YardWall",-6,17,126),("SaltBench",-13,26,5),
        ("CourtWall",-39,16,-85),("KilnStack",-44,19,8),("YardWall",19,17,-124),
        ("SaltBench",11,9,0),("YardWall",12,27,176),("Stores",25,27,164),
        ("KilnStack",40,9,3),("CourtWall",8,-21,-90),("SaltBench",16,-22,174),
        ("KilnStack",29,-26,88),("CourtWall",12,-33,167),("YardWall",-9,-14,89),
        ("YardWall",-19,-9,-12),("SaltBench",-22,-25,36),("KilnStack",-31,-15,37),
        ("YardWall",-38,-23,34)])
    # Pairs of occupied frontages across the six long gaps on the way to market.
    place((362,339),[
        ("Bakery",-5,9,-34),("Farm",10,-9,147),("YardWall",-15,4,-38),
        ("SaltBench",2,13,55),("YardWall",2,-15,149),("SaltBench",17,-1,66)])
    place((509,402),[
        ("SaltArcade",-7,9,-17),("MerchantHouse",16,-6,153),("SpiceStall",-15,4,-12),
        ("YardWall",1,11,-26),("SaltBench",8,-9,71),("RugStall",21,2,-116)])
    place((455,681),[
        ("Smithy",7,9,33),("Farm",-2,-12,-139),("YardWall",-2,12,-148),
        ("KilnStack",15,3,33),("YardWall",-17,0,-76),("KilnStack",6,-15,-48)])
    place((748,409),[
        ("Smithy",10,13,28),("Farm",-4,-10,-150),("KilnStack",21,6,31),
        ("YardWall",1,16,-58),("YardWall",6,-14,-144),("KilnStack",-15,-4,-149)])
    place((771,622),[
        ("SaltArcade",7,-10,159),("MerchantHouse",-16,6,-33),("RugStall",16,-4,164),
        ("YardWall",-2,-11,154),("SpiceStall",-20,-1,-28),("SaltBench",-8,11,-119)])
    place((915,684),[
        ("Barn",-10,8,-33),("Bakery",5,-10,152),("YardWall",-4,15,-33),
        ("SaltBench",-18,1,55),("YardWall",15,-4,155),("SaltBench",-4,-12,-110)])
    # An inn covers the north approach. Leave a way around the well on either side.
    place(WELLS,[
        ("Inn",-24,48,2),("CourtWall",-9,28,173),("CourtWall",-6,44,-139),
        ("CourtWall",-36,12,90),("SaltBench",-38,20,0),("CourtWall",-26,-9,-96),
        ("SaltBench",-51,-21,5),("SaltBench",37,26,-52),
        ("CourtWall",19,11,-84),("CourtWall",23,14,-90)])
    # Break up the open haul yard and give the west path a ruined flank.
    place(QUARRY,[
        ("SaltBench",-22,8,10),("CourtWall",-9,17,-92),("KilnStack",12,46,-15),
        ("YardWall",-2,59,5),("KilnStack",24,-20,4),("CourtWall",15,-48,-94),
        ("YardWall",-46,-29,92),("Ruin",-50,-6,-145),("KilnStack",-48,-20,38),
        ("CourtWall",-4,-28,-92),("KilnStack",44,-9,120)])
    # Keep the main crossroads open. Turn the stalls into the side streets.
    place(MARKET,[
        ("Drapers",-32,61,37),("SpiceStall",-43,10,91),("CourtWall",-47,24,-93),
        ("SaltBench",-45,35,-12),("SpiceStall",27,19,180),("CourtWall",44,13,158),
        ("RugStall",45,-12,-90),("SaltBench",-48,-38,3)])
    # Offset the kiln stacks so neither end of the works sees straight through.
    place(KILNS,[
        ("Barn",-40,-37,-145),("KilnStack",28,6,2),("CourtWall",-39,19,225),
        ("KilnStack",-53,16,90),("CourtWall",-26,36,178),("YardWall",4,29,90),
        ("KilnStack",27,17,92),("CourtWall",34,7,2),("KilnStack",9,43,2),
        ("CourtWall",24,46,-175),("CourtWall",-9,-42,179),("KilnStack",-8,-49,90),
        ("KilnStack",-28,-10,-179),("CourtWall",15,-20,177),("KilnStack",29,-18,90),
        ("CourtWall",46,-18,35)])
    # Split the freight court into a covered bypass and an open truck lane.
    place(GATE,[
        ("Lodge",18,41,2),("CourtWall",-26,-10,1),("YardWall",-34,32,64),
        ("Stores",-40,30,-38),("SaltBench",-46,33,-40),("CourtWall",-30,7,90),
        ("Stores",-4,41,3),("SpiceStall",30,29,179),("SaltBench",14,11,108),
        ("CourtWall",40,24,-36),("Stores",29,-9,179),("CourtWall",38,-8,3),
        ("KilnStack",28,-30,92),("SaltBench",-36,-17,179)])
    lots=[]
    for p in props:
        lot=p.copy()
        if plan:=plans.get(p["model"]):
            lot["model"]=plan["lot"]
            if p["radius"]>radii[plan["lot"]]:
                lot["half"]=(plan["x"],plan["z"])
        lots.append(lot)
    return lots,props,old_town


def blocks_alley(x,z,r):
    u,v=x-MARKET[0],z-MARKET[1]
    if hypot(u,v)>MARKET_RADIUS+r: return False
    for a,b in BASES+FLANKS:
        dx,dz=a-MARKET[0],b-MARKET[1]
        if dx*u+dz*v>0 and abs(dx*v-dz*u)/hypot(dx,dz)<=r+1: return True
    return False


def survey(lots,walk,walls,footpaths):
    lanes=[(width/2,cKDTree(path(nodes))) for width,nodes in ROADS]
    for i,(_,nodes) in enumerate(ROADS):
        for x,z in (nodes[0],nodes[-1]):
            if 0<x<W and 0<z<H:
                assert any(i!=j and line.query((x,z))[0]<w for j,(w,line) in enumerate(lanes)), (x,z)
    points=[(p["x"],p["z"]) for p in lots]+SITES
    margin=np.minimum.reduce([line.query(points)[0]-w for w,line in lanes])
    for i,(x,z) in enumerate(SITES,len(lots)):
        assert margin[i]>6 and walk[z,x]>6, (x,z)
    clearance=list(footpaths)
    for route in footpaths:
        for end in (route[0],route[-1]):
            assert any(line.query(end)[0]<w for w,line in lanes), ("Footpath misses street",end)
        # A diagonal step also needs both adjacent cells clear at the corner.
        x,z=np.floor(route).T+.5
        clearance.extend((np.c_[x,z],np.c_[x[:-1],z[1:]],np.c_[x[1:],z[:-1]]))
    trail=cKDTree(np.concatenate(clearance))
    for i,p in enumerate(lots):
        x,z,r=p["x"],p["z"],p["radius"]
        if wall:=walls.get((x,z)):
            for a,b in zip(wall,wall[1:]):
                assert trail.query(np.linspace(a,b,40))[0].min()>.7, ("Footpath crosses wall",p)
        else:
            assert trail.query((x,z))[0]>r+.55, ("Footpath crosses lot",p)
        assert margin[i]>r+.5 and walk[z,x]>r+1, ("Obstructed approach",p)
        if "half" in p:
            assert margin[i]>hypot(*p["half"])+1, ("Hall corner too close to road",p)
        assert all(hypot(x-a,z-b)>r+APRON for a,b in BASES+FLANKS), ("Blocked camp",p)
        assert not blocks_alley(x,z,r), ("Blocked market alley",p)
        for q in lots[:i]:
            assert hypot(q["x"]-x,q["z"]-z)>q["radius"]+r+.5, ("Overlapping lots",p,q)
    for a,b in TOWNS:
        count=sum(1 for p in lots if p["model"] in ("Barn","Farm","Mill","Hangar") and
                  hypot(p["x"]-a,p["z"]-b)<=20)
        assert count>=2, (a,b,count)
        print((a,b),count,"garrisons in flag")


def relief(rng):
    x,z=X,Z
    def field(k):
        return noise(rng,W+1,H+1,k,round(k*H/W))
    # The crust follows a chain of shallow depressions, low between the
    # protruding fingers of red sandstone. The same shoreline drives the tint.
    swell,fold,cut,chip=map(field,[11,32,75,177])
    u=x+15*fold+6*cut+3*chip
    v=z+12*field(23)+6*field(57)+2*field(163)
    def basin(a,b,length,width,lean):
        return np.hypot((u-a+lean*(v-b))/length,(v-b)/width)
    pan=np.minimum.reduce([basin(517,507,116,65,.42),basin(717,518,159,93,-.39),
                           basin(639,522,110,39,-.41),basin(488,444,58,38,.63)])
    salt=ease((1.12-pan)*3.6)
    # Strata weather in steps. Fork the scarps at the approaches to the
    # quarry, then leave isolated stacks and a broad red apron on the lee.
    bed=np.zeros_like(pan)
    for a,b,length,width,lean,high in [
        (34,696,140,96,-.58,19),(162,572,48,130,.32,15),(259,678,39,96,-.24,13),
        (306,929,62,112,.62,17),(419,891,67,50,-.62,14),(510,932,45,121,.61,19),
        (422,698,32,82,.33,12),(463,628,50,50,.63,9),(358,470,52,104,-.47,14),
        (184,337,77,41,.36,8),(74,297,43,77,-.58,9),(363,210,50,53,-.5,12),
        (574,324,39,107,-.62,13),(688,359,32,48,.67,8),(685,714,51,104,.32,12),
        (805,763,29,52,-.24,9),(935,855,65,31,.42,9),(934,571,48,96,-.41,11),
        (1054,672,38,64,.56,10),(1187,661,49,92,.28,11),(1249,367,81,96,-.34,18),
        (1128,452,51,113,.4,16),(1014,293,30,75,.28,12),(952,123,73,42,.68,13),
        (822,122,57,74,-.27,15),(711,59,61,84,.76,18)]:
        r=basin(a,b,length,width,lean)
        stack=.32*ease(1.65-r)+.36*ease((1.12-r)*2.8)+.32*ease((.72-r)*3.5)
        bed=np.maximum(bed,high*stack)
    # Windward ramps have a long run-up and short, steep slip faces. Break
    # each train over a shoulder before the next crest appears.
    dune=ease(np.maximum.reduce([(285-z+.31*(620-x))/166,(z-730+.3*(x-640))/168,
                                 (328-x+84*swell)/182,(x-975+84*swell)/189]))
    dune*=1-ease(bed/6)
    phase=(x*.53+z+22*swell+7*fold+11*np.sin(x*.041+z*.013))/47
    sand=1-abs(phase%1-.7)/np.where(phase%1>.7,.3,.7)
    h=4.9+1.9*swell+.7*fold+.28*cut
    h+=bed*(1+.056*cut+.038*chip)+dune*(4.2+2*swell)*ease(sand)
    h+=(1.6+.08*cut-h)*ease((1.42-pan)*2.2)
    return h,salt,dune


def grade(h,roads,lots,town_apron):
    lanes,_=ground.roadmask(SPAN,roads)
    verge=distance_transform_edt(np.asarray(lanes)==0)[NORTH-H:NORTH+1,32:33+W][::-1].astype("f")
    # Cut through the narrow spurs and grade the passes, preserving the
    # exposed walls beyond the shoulders instead of smoothing the whole map.
    roadbed=gaussian_filter(h,23)
    h=h+(np.minimum(roadbed,7.5)-h)*ease((28-verge)/23)
    for a,b in BASES+TOWNS:
        home=(a,b) in BASES
        apron=64 if home else town_apron
        d=np.hypot(X-a,Z-b)
        h+=((5.5 if home else h[b,a])-h)*ease(1-(d-apron)/(58 if home else 31))
    for a,b,r in [(a,b,9) for a,b in SITES]+[(p["x"],p["z"],p["radius"]+1) for p in lots]:
        reach=ceil(r+7)
        area=np.s_[b-reach:b+reach+1,a-reach:a+reach+1]
        d=np.hypot(X[:,area[1]]-a,Z[area[0]]-b)
        h[area]+=(h[b,a]-h[area])*ease((r+7-d)/7)
    return np.round(h,2),verge


def scatter_mask(lots,verge):
    clear=verge>4
    for p in lots:
        a,b=p["x"],p["z"]
        reach=ceil(p["radius"]+3)
        area=np.s_[b-reach:b+reach+1,a-reach:a+reach+1]
        clear[area] &= np.hypot(X[:,area[1]]-a,Z[area[0]]-b)>p["radius"]+3
    return clear


def scatter(lots,h,verge,salt,walk,rng):
    # Coppices survive around the two watered settlements. Elsewhere the
    # windbreaks diminish to thorn, dry bunchgrass, and loose caprock.
    rnd=Random(3207)
    x,z=X,Z
    clear=scatter_mask(lots,verge)&(salt<.31)
    for a,b in BASES+SITES+TOWNS:
        clear &= np.hypot(x-a,z-b)>(69 if (a,b) in BASES else 13)
    groves=np.zeros_like(h)
    for a,b,w,l in [(241,302,24,57),(322,239,34,22),(269,217,23,34),(934,779,47,16),
                    (1043,717,22,46),(662,547,23,13),(214,489,19,32),(1094,512,24,42)]:
        groves+=np.exp(-((x-a+.3*(z-b))/w)**2-((z-b)/l)**2)
    clusters=noise(rng,W+1,H+1,42,36)+noise(rng,W+1,H+1,123,97)*.62
    slope=np.hypot(*np.gradient(h))
    props=[]
    for _ in range(46000):
        a,b=rnd.randrange(4,W-3),rnd.randrange(4,H-3)
        if not clear[b,a]: continue
        grove=groves[b,a]
        growth=clusters[b,a]
        variety=None
        if walk[b,a]>4 and grove+.21*growth>.37 and rnd.random()<.58:
            model=rnd.choice(["Aspen0","Aspen1","Aspen1"])
            if model=="Aspen1" and growth<.6: variety="Copper"
        elif walk[b,a]>4 and growth+.69*slope[b,a]>.78 and h[b,a]>5:
            model="Stone"
            variety=rnd.choice(["Ledge","Scree",None])
        elif grove+growth>.71 and slope[b,a]<.25:
            model="Brush"
            if rnd.random()<.73: variety="Briar"
        elif slope[b,a]<.22 and rnd.random()<.06+.25*grove+.14*growth:
            model="Tuft"
        else: continue
        p=dict(model=model,x=a,z=b,size=round(rnd.uniform(.56,1.03),2),yaw=rnd.randrange(360),
               radius=-1 if model=="Tuft" else 0)
        if variety: p["variety"]=variety
        props.append(p)
        if model!="Tuft": clear[b-3:b+4,a-3:a+4]=False

    return props


def crust(salt,rng,unit):
    # Jittered salt polygons. Sample only the evaporite beds, with a raised
    # white lip and a darker seam where neighbouring crystals meet.
    y,x=np.nonzero(salt>.02)
    points=np.column_stack([x,y]).astype("f")/(unit*4.2)
    seeds=np.mgrid[:int(points[:,0].max())+3,:int(points[:,1].max())+3].reshape(2,-1).T
    a,b=cKDTree(seeds+rng.uniform(-.46,.46,seeds.shape)).query(points,k=2)[0].T
    salt[y,x]*=.92+.09*np.exp(-((b-a-.13)*9)**2)-.19*np.exp(-((b-a)*18)**2)


def paving(tint,x,z,lane,grain,wash):
    # Worn limestone across the shared courts. Sand returns over the edges
    # and the caravan tracks wear through the flags at the crossing.
    u,v=x[0]-MARKET[0],z[:,0]-MARKET[1]
    rows=np.ix_(abs(v)<57,abs(u)<116)
    u,v=u[rows[1]],v[rows[0]]
    def court(a,b,w,h,cut):
        dx,dz=abs(u-a)-w,abs(v-b)-h
        return np.maximum(np.maximum(dx,dz),dx+dz+cut)
    edge=np.minimum.reduce([court(0,0,34,19,6),court(-97,15,11,21,4),court(-59,14,16,11,5),
                            court(44,36,18,10,7),court(-28,-37,12,9,4)])
    wear=ease(.73-.24*edge+.23*wash[rows]+.13*grain[rows])*(1-.81*lane[rows])
    row=np.floor(v)
    joint=np.minimum(abs((u*.72+.5*row+.5)%1-.5),abs((v+.5)%1-.5))
    stone=rgb("d5b187")*(1-.16*ease(1-joint*6)+.057*np.sin(13*row+5*np.floor(u*.72+.5*row)))[:,:,None]
    tint[rows]+=(stone-tint[rows])*wear[:,:,None]


def wall_lines(lots):
    # Mirror model x before turning the two arms, just as Battlefield does.
    models=json.loads((OUT/"Masonry.json").read_text())["models"]
    paths={p["name"]:p["wallPath"] for p in models if "wallPath" in p}
    assert all(len(paths[name])>=2 for name in ("CourtWall","YardWall"))
    walls={}
    for p in lots:
        if line:=paths.get(p.get("variety")):
            x,z,yaw=p["x"],p["z"],radians(p["yaw"])
            c,s=cos(yaw)*p["size"],sin(yaw)*p["size"]
            walls[x,z]=[(x-c*v["x"]+s*v["y"],z+s*v["x"]+c*v["y"]) for v in line]
    return walls


def pixels(line,scale,west=0,north=H):
    return [((x-west)*scale,(north-z)*scale) for x,z in line]


def surface(lots,props,h,salt,dune,rng,walls,footpaths):
    n=4096
    unit=n/SPAN
    def patch(k):
        return noise(rng,n,n,k)
    def mask(layer,blur):
        return np.asarray(layer.filter(ImageFilter.GaussianBlur(unit*blur)),dtype="f")/255

    alt,slope,basin=ground.landform(h,n)
    grain=.68*patch(1971)+.48*patch(912)
    chips=patch(369)
    wash=patch(64)+.46*patch(218)
    drift=project(dune,n)
    x=(np.arange(n,dtype="f")[None,:]+.5)/unit-32
    z=NORTH-(np.arange(n,dtype="f")[:,None]+.5)/unit
    # Ripples run across the prevailing wind and peter out on rock.
    ripple=np.sin(z*4.5+x*2.4+wash*4+chips*1.3)
    sand=saturate(.43+drift*.45+.28*patch(16)+.14*wash-.21*basin)
    tint=rgb("b7875e")+(rgb("e4bd7f")-rgb("b7875e"))*sand[:,:,None]
    stratum=np.sin(alt*3.48+chips*.81+wash*1.3+grain*.4)
    rock=saturate((slope-.26)*3.6+.35*wash+.41*chips+.25*grain+.43*saturate((alt-8)/5))
    oxide=saturate(.44+.39*patch(25)+.13*wash+.19*stratum-.24*basin)
    ledge=rgb("8a5946")+(rgb("ca8961")-rgb("8a5946"))*oxide[:,:,None]
    tint+=(ledge-tint)*rock[:,:,None]
    del ledge,oxide,sand
    salt=saturate(project(salt,n)+(.14*wash+.11*chips+.1*grain)*saturate(2.6-alt))
    crust(salt,rng,unit)
    tint+=(rgb("ebe0c4")-tint)*salt[:,:,None]
    exposure=1+grain*.086+chips*.045+wash*.038-.075*basin+rock*(.12*stratum+.094*grain)
    exposure+=drift*(.036*ripple+.061*patch(22))*(1-rock)
    del alt,drift,ripple,slope,stratum

    # The wheel paths, yards, and tracks to doorways come from the same
    # splines and wall bearings as the packed lanes and garrison survey.
    lanes,ruts=ground.roadmask(n,ROADS,verge=True)
    frontages=[p for p in lots if (p["x"],p["z"]) not in walls]
    yards,access=ground.farmyards(frontages,n,BASES[0],ROADS)
    pad=ImageDraw.Draw(yards)
    wear=ImageDraw.Draw(access)
    for route in footpaths:
        line=pixels(route,unit,-32,NORTH)
        pad.line(line,145,round(unit*1.8),joint="curve")
        wear.line(line,148,round(unit*.95),joint="curve")
    contact=Image.new("L",(n,n))
    stamp=ImageDraw.Draw(contact)
    for p in props:
        if p["model"]=="Tuft": continue
        if wall:=walls.get((p["x"],p["z"])):
            line=pixels(wall,unit,-32,NORTH)
            pad.line(line,215,round(unit*2.2),joint="curve")
            stamp.line(line,255,round(unit*1.2),joint="curve")
            continue
        a,b=(p["x"]+32)*unit,(NORTH-p["z"])*unit
        r=unit*max(p["radius"],p["size"]*(1.76 if p["model"].startswith("Aspen") else .91))
        stamp.ellipse((a-r,b-r,a+r,b+r),255)
    lane=saturate(mask(lanes,.31)*(1.18+.13*grain))
    rut=np.maximum(mask(ruts,.16),mask(access,.18))*saturate(.79+.36*chips+.25*grain)
    verge=saturate(mask(lanes,1.33)-lane)
    apron=mask(yards,.58)*saturate(.95+.19*grain)
    earth=saturate(np.maximum(lane,apron)+rut*.44)
    # A darker compacted stripe on pale salt and a lip of kicked-up sand.
    tint+=(rgb("997253")-tint)*earth[:,:,None]
    tint+=(rgb("d8ad7e")-tint)*(verge*1.27)[:,:,None]
    paving(tint,x,z,lane,grain,wash)
    exposure*=1-.24*rut+.052*lane*wash+.047*apron
    gravel=saturate(rock*.94+salt*.27+grain*.18)*(1-earth)
    gravel+=earth*saturate(.44+.3*chips+.18*wash-.25*rut)+.63*verge
    exposure*=1-.23*mask(contact,.74)-.11*mask(contact,2)
    atlas=image(tint*exposure[:,:,None])
    plan=atlas.resize((SPAN,SPAN),Image.Resampling.BOX).crop((32,NORTH-H,32+W,NORTH))
    atlas.putalpha(image(255*earth))
    atlas.save(OUT/"RedSaltGround.png")
    # Gravel is the only varying cover weight on Red Salt.
    image(saturate(gravel)*255).resize((2048,2048),Image.Resampling.BOX).save(OUT/"RedSaltCover.png")
    ground.far_cover(props,"RedSaltCanopy.png",folder=OUT)
    return plan


def district(h,buildings,growth,plans,walls,footpaths):
    # Two texels per metre. Sample cell centres north up, just like the HUD.
    from scipy.ndimage import map_coordinates
    z,x=np.ogrid[0:2*H,0:2*W]
    level=map_coordinates(h,np.broadcast_arrays(H-(z+.5)/2,(x+.5)/2),order=1)
    smooth=gaussian_filter(level,3)
    south,east=np.gradient(smooth,.5)
    # Raking light from the northwest and a thin isoline every three metres.
    slope=np.hypot(south,east)
    light=(south+east)*68/(1+slope)
    contour=np.abs((smooth+1.5)%3-1.5)/np.maximum(.025,slope)
    light-=17*saturate(1-contour)
    light+=np.clip((smooth-gaussian_filter(smooth,14))*6,-15,14)
    # The field atlas carries the actual access paths, yards and rock beds.
    # Keep their local contrast under the height wash and surveyed road ink.
    with Image.open(OUT/"RedSaltGround.png") as atlas:
        soil=atlas.convert("L").resize((2*SPAN,2*SPAN),Image.Resampling.LANCZOS)
    soil=np.asarray(soil.crop((64,2*(NORTH-H),64+2*W,2*NORTH)),dtype="f")
    light+=.18*(soil-154)+.54*(soil-gaussian_filter(soil,9))
    color=rgb("344545")+saturate((smooth-2)/18)[:,:,None]*rgb("443721")
    paper=image(color+light[:,:,None])
    # Draw smooth shoulders alongside the road spline. Rounding each short
    # segment to the output grid made the curves visibly stair-step at 8x.
    k=8
    ink=Image.new("RGBA",(W*k,H*k))
    d=ImageDraw.Draw(ink)
    edges=Image.new("L",ink.size)
    cover=ImageDraw.Draw(edges)
    for p in growth:
        if p["model"]=="Tuft": continue
        tree=p["model"].startswith("Aspen")
        stone=p["model"]=="Stone"
        r=k*p["size"]*(2.1 if tree else .9)
        a,b=k*p["x"],k*(H-p["z"])
        d.ellipse((a-r*.6,b-r*.5,a+r*1.5,b+r*1.6),"#233234")
        d.ellipse((a-r,b-r,a+r,b+r),"#676761" if stone else "#466453")
        d.ellipse((a-r*.9,b-r*.9,a+r*.34,b+r*.34),"#868278" if stone else "#768764")
    for route in footpaths:
        d.line(pixels(route,k),"#938369",width=k,joint="curve")
    roads=[]
    for width,nodes in sorted(ROADS):
        points=path(nodes)*[k,-k]+[0,H*k]
        tangent=np.gradient(points,axis=0)
        normal=tangent[:,::-1]*[1,-1]/np.linalg.norm(tangent,axis=1)[:,None]
        roads.append((width,points,normal))
    for fraction in (.56,.43,.30):
        for width,points,normal in roads:
            offset=normal*k*width*fraction
            fill="#1d2a2c" if fraction==.56 else "#918268" if fraction==.43 else (
                "#eed092" if width>5 else "#bfb69b" if width>=4 else "#959a87")
            ribbon=list(map(tuple,np.concatenate((points+offset,(points-offset)[::-1]))))
            d.polygon(ribbon,fill)
            if fraction==.43: cover.polygon(ribbon,255)
    # Use room dimensions, not the radius cleared for the yard. The two
    # relay houses are placed by Battlefield rather than the prop survey.
    half={name:(p["x"],p["z"]) for name,p in plans.items()}
    half.update(Farm=(2.845,2.85),Mill=(3.1,2.85),Barn=(3.9,3.37),Ruin=(2.9,2.9))
    relays=[dict(x=x,z=z,model=model,yaw=yaw) for (x,z),model,yaw in
            [(SITES[0],"Farm",12),(SITES[2],"Mill",-34)]]
    for p in buildings+relays:
        a,b=p["x"],H-p["z"]
        c,s=cos(radians(p["yaw"])),sin(radians(p["yaw"]))
        def at(u,v):
            return k*(a+c*u-s*v),k*(b+s*u+c*v)
        model=p["model"]
        if model not in half:
            r=p["radius"]*.68
            if wall:=walls.get((p["x"],p["z"])):
                line=pixels(wall,k)
                d.line(line,"#19292a",width=11,joint="curve")
                d.line(line,"#c6b998",width=6,joint="curve")
            else:
                rectangle=[at(-r,-r/2),at(r,-r/2),at(r,r/2),at(-r,r/2)]
                d.polygon(rectangle,"#867c62",outline="#253637",width=3)
            continue
        w,l=half[model]
        corners=[at(-w,-l),at(w,-l),at(w,l),at(-w,l)]
        shadow=min(2.4,.4*min(w,l))*k
        d.polygon([(x+shadow,y+shadow) for x,y in corners],"#152124")
        cover.polygon(corners,255)
        d.polygon(corners,"#bcb59e")
        d.line(corners+[corners[0]],"#162527",width=k//2)
        plan=plans.get(model,{})
        if plan.get("family")!="bazaar":
            # Keep the ridgeline legible from either approach.
            edge=min(w,l)*.64
            d.polygon([at(-w,0),at(w,0),*corners[2:]],"#747e79")
            d.polygon([corners[0],at(-w+edge,0),corners[3]],"#989888")
            d.polygon([corners[1],at(w-edge,0),corners[2]],"#666f6d")
            d.line([at(-w+edge,0),at(w-edge,0)],"#e5d5ae",width=4)
        elif model in ("GrandBazaar","SaltExchange","SaltArcade"):
            # The domes are landmarks for switching back to the field.
            for u in ((-2.15,0,2.15) if model=="SaltArcade" else (0,)):
                cx,cy=at(u,0)
                r=k*{"GrandBazaar":2.96,"SaltExchange":4.04,"SaltArcade":1.02}[model]
                for offset,size,tone in ((.15,1,"#514d45"),(0,.95,"#9b7354"),(-.22,.62,"#d6b07b"),(-.36,.23,"#f4dcaa")):
                    d.ellipse((cx+r*(offset-size),cy+r*(offset-size),cx+r*(offset+size),cy+r*(offset+size)),tone)
        elif model=="DryingHall":
            for u in (-5.3,0,5.3):
                d.line([at(u,1-l),at(u,l-1)],"#737d78",width=2*k)
        else:
            d.polygon([at(-w+.6,-l+.6),at(w-.6,-l+.6),at(w-.6,l-.6),at(-w+.6,l-.6)],"#86877a")
            d.polygon([at(w-3,l-3),at(w-1,l-3),at(w-1,l-1),at(w-3,l-1)],"#d6c59e")
    ink=ink.resize(paper.size,Image.Resampling.LANCZOS)
    paper.paste(ink,mask=ink.getchannel("A"))
    # Filter coverage before reduction so the shader can recover a fine
    # edge on magnification from the same BC7 lookup as the district colour.
    coverage=edges.filter(ImageFilter.GaussianBlur(.52*k)).resize(paper.size,Image.Resampling.BOX)
    assert coverage.getextrema()==(0,255)
    for p in buildings+relays:
        if p["model"] in half:
            assert coverage.getpixel((int(2*p["x"]),int(2*(H-p["z"]))))>240, p
    paper.putalpha(coverage)
    save(paper,OUT/"RedSaltDistrict.png")


def chart(plan,h,lots,props,walls):
    dz,dx=np.gradient(h)
    # Sun in the northwest. Ink a hairline at each three metres of ascent.
    shade=np.clip((dz-dx)*62,-63,43)+.75*h-22*(h%3<.16)-8
    paper=image(np.asarray(plan,dtype="f")+shade[-2::-1,:W,None])
    chart=paper.resize((W*3,H*3),Image.Resampling.BICUBIC)
    d=ImageDraw.Draw(chart)
    for p in props:
        if p["model"] in ("Brush","Stone") or p["model"].startswith("Aspen"):
            a,b=3*p["x"],3*(H-p["z"])
            r=p["size"]*(8 if p["model"].startswith("Aspen") else 4)
            d.ellipse((a-r,b-r,a+r,b+r),"#80523a" if p["model"]=="Stone" else "#566638")
    # Print all casings first so junctions read as continuous tracks.
    roads=[(w,[(a*3,(H-b)*3) for a,b in path(nodes)]) for w,nodes in ROADS]
    for width,line in roads:
        d.line(line,"#573b31",round(width*2.4)+6,joint="curve")
    for width,line in sorted(roads):
        d.line(line,"#fff1bd" if width>4 else "#e8c490",round(width*2.4),joint="curve")
    for p in lots+[dict(x=a,z=b,radius=4,yaw=0,model="Relay") for a,b in SITES]:
        if wall:=walls.get((p["x"],p["z"])):
            line=pixels(wall,3)
            d.line(line,"#332a29",width=6,joint="curve")
            d.line(line,"#efd4a4",width=3,joint="curve")
            continue
        a,b=3*p["x"],3*(H-p["z"])
        yaw=radians(p["yaw"])
        c,s=cos(yaw),sin(yaw)
        r=p["radius"]
        w,l=p.get("half",(r,r*(1.14 if p["model"]=="Hangar" else .8)))
        w,l=3*w,3*l
        d.polygon([(a+c*u-s*v,b+s*u+c*v) for u,v in [(-w,-l),(w,-l),(w,l),(-w,l)]],
                  "#efd4a4" if p["model"]=="Landmark" else "#a24832",outline="#332a29",width=4)
        d.line((a-.74*w*c,b-.74*w*s,a+.74*w*c,b+.74*w*s),"#eda777",2)
    chart=chart.resize((W,H),Image.Resampling.LANCZOS)
    chart.save(Path(__file__).with_name("RedSalt.png"))
    chart.save(Path(__file__).parents[1]/"Site/media/red-salt.webp",quality=93,method=6)


def bake():
    walk=approaches()
    plans={p["name"]:p for p in json.loads((OUT/"Architecture.json").read_text())["buildings"]}
    lots,props,old_town=streets(walk,plans)
    walls=wall_lines(lots)
    footpaths=[path(nodes)+town+.5 for town,nodes in FOOTPATHS]
    survey(lots,walk,walls,footpaths)
    rng=np.random.default_rng(8802)
    terrain,salt,dune=relief(rng)
    # Clear the new streets and camps after scattering so the same random
    # draws still place every tree and boulder outside town.
    h,verge=grade(terrain,ROUTES,lots[:old_town],37)
    growth=scatter(lots[:old_town],h,verge,salt,walk,rng)
    h,verge=grade(terrain,ROADS,lots,60)
    clear=scatter_mask(lots[old_town:],verge)
    for a,b in FLANKS:
        d=np.hypot(X-a,Z-b)
        h+=np.round((h[b,a]-h)*ease((2*APRON-d)/APRON),2)
        clear &= d>APRON
    props.extend(p for p in growth if clear[p["z"],p["x"]] and not blocks_alley(p["x"],p["z"],3))
    ground.export("RedSalt",BASES[0],props,SITES,ROADS,h,folder=OUT)
    plan=surface(lots,props,h,salt,dune,rng,walls,footpaths)
    district(np.rint(h*100).astype("f")/100,props[:len(lots)],props[len(lots):],plans,walls,footpaths)
    chart(plan,h,lots,props,walls)


if __name__=="__main__":
    bake()
