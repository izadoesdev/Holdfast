"""Bake only Red Salt with .art-env/bin/python Art/red_salt.py."""
import json
from math import ceil, cos, hypot, radians, sin
from pathlib import Path
import re

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import distance_transform_edt, gaussian_filter, map_coordinates
from scipy.spatial import ConvexHull, cKDTree

import ground
from ground import H, NORTH, SHRUBS, SPAN, TREES, W, X, Z, ease, path, project, saturate
from hud import FIELD as OUT, save
from paint import encoded, image, linear, noise, rgb

BASES = [(160,86),(1120,938)]
WELLS, QUARRY, MARKET, KILNS, GATE = TOWNS = [(284,266),(395,794),(640,512),(885,230),(996,758)]
SITES = [(427,366),(610,580),(853,658)]
MARKET_RADIUS = 150
HARDPAN = rgb("cfbb98")
FLANKS = [(158,936),(1134,80)]
APRON = 32
# Trees and boulders stay this far off the straight walks from each camp to each town.
LANE = 6

# Freight enters at the south and north gates. The caravan road climbs from
# well to well, meeting the quarry haulers on the pan's narrow strip of marl.
ROUTES = [
    (4.5,[(150,-48),(150,73)]), (4.5,[(1130,1072),(1130,951)]),
    (5.7,[(-45,40),(55,58),(150,73),(214,112),(259,183),(279,232),WELLS,
          (290,299),(362,339),(438,391),(509,402),(554,461),(598,506),(617,511),
          MARKET,(663,513),(682,518),(726,563),(771,622),(842,633),(915,684),
          (988,722),GATE,(1002,793),(1026,836),(1068,914),(1130,951),(1214,974),(1326,966)]),
    (5.3,[(217,1076),(267,952),(347,896),(390,832),QUARRY,(401,755),(455,681),
          (551,616),(606,563),(636,535),MARKET,(644,489),(674,461),(697,439),(748,409),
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
    (3.7,[(598,506),(609,531),(636,535),(667,538),(682,518)]),
    (3.7,[(682,518),(671,493),(644,489),(613,486),(598,506)]),
    (3.3,[(674,461),(698,455),(770,468),(875,522)]),
]

# The newer quarters. The lanes around the market run the same way on both sides of the crossing.
LANES = [
    # Salt Market: west caravan yards, north residences, east warehouses
    # and the dyers' lanes on the south side of the pan.
    (3.6,[(519,551),(524,522),(529,495),(560,488)]),
    (4.2,[(554,461),(560,488),(560,524),(570,559)]),
    (4.2,[(560,512),(581,511),(598,506)]),
    (3.3,[(562,538),(584,543),(598,541),(609,531)]),
    (3.7,[(635,569),(669,567),(694,562),(718,550)]),
    (3.2,[(636,535),(635,569)]),
    (3.4,[(667,538),(669,567)]),
    (4.2,[(682,518),(699,513),(732,514),(752,531),(748,567),(726,563)]),
    (3.8,[(732,514),(731,487),(731,456)]),
    (3.3,[(671,493),(682,483),(696,481),(718,486),(731,487)]),
    (3.7,[(645,455),(611,457),(586,462),(562,474)]),
    (3.2,[(644,489),(645,455)]),
    (3.4,[(613,486),(611,457)]),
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

# Worn foot shortcuts between streets. Cell centres are relative to each origin.
# Keep them out of ROADS, which also defines truck lanes and no-build strips.
FOOTPATHS = [
    (WELLS,[(6,0),(21,18),(30,27),(32,27),(36,23),(40,23),(41,19),(47,9),(47,2)]),
    (WELLS,[(-50,-2),(-31,-5),(-15,-5),(-6,-15),(0,-19)]),
    (QUARRY,[(-48,-12),(-35,-11),(-24,-4),(-17,-4),(-11,-5),(-10,-9),(2,-13)]),
    (QUARRY,[(15,0),(21,5),(22,11),(23,19),(16,23),(17,30),(14,36),(14,48),(2,46),(0,45),(-7,50)]),
    (MARKET,[(-41,3),(-38,9),(-45,14),(-49,18),(-49,21),(-49,25),(-45,28),(-36,28),(-24,28),(-14,25),(-5,29)]),
    (MARKET,[(6,24),(13,23),(17,20),(22,20),(26,22),(36,18)]),
    (MARKET,[(40,-4),(37,-10),(44,-15),(48,-19),(48,-22),(48,-26),(44,-29),(35,-29),(23,-29),(13,-26),(4,-30)]),
    (MARKET,[(-7,-25),(-14,-24),(-18,-21),(-23,-21),(-27,-23),(-37,-19)]),
    (KILNS,[(-43,0),(-42,13),(-33,9),(-32,5),(-18,3),(-9,4),(-5,9),(-12,20),(-11,25),(-14,30)]),
    (KILNS,[(0,17),(15,17),(22,16),(25,14),(31,13),(38,6),(42,7),(47,11)]),
    (GATE,[(-47,-1),(-41,2),(-41,10),(-47,16),(-35,37),(-25,33),(-18,27),(-12,20),(-4,21),(1,24)]),
    (GATE,[(-48,-2),(-52,-15),(-49,-24),(-44,-23),(-42,-19),(-31,-24),(-20,-18),(-6,-19),(-3,-16)]),
    # Paths through the outer wards meet the freight lanes at both ends.
    ((0,0),[(434,450),(456,445),(479,448),(504,458),(530,475),(560,486)]),
    ((0,0),[(430,473),(451,472),(476,473),(497,482),(529,495)]),
    ((0,0),[(541,689),(566,665),(591,644),(630,636),(662,620),(670,600),(669,567)]),
    ((0,0),[(669,567),(677,590),(701,602),(732,597),(755,589),(791,562),(858,560)]),
    ((0,0),[(794,628),(804,606),(817,586),(858,560)]),
    ((0,0),[(719,425),(755,435),(793,412),(826,407),(855,389),(882,373)]),
    ((0,0),[(774,469),(777,424),(763,383),(743,364),(705,314)]),
    ((0,0),[(690,455),(699,420),(726,398),(755,366),(762,344),(770,337)]),
    ((0,0),[(474,667),(500,680),(527,670),(543,648)]),
    ((0,0),[(852,583),(872,569),(875,541),(876,520)]),
    ((0,0),[(468,396),(489,365),(488,344),(467,327),(443,316)]),
    ((0,0),[(490,543),(498,568),(525,572),(535,554)]),
]


def approaches():
    # Keep clear foot entries from both mustering aprons. The lanes bend for
    # vehicles, but people can cut straight across the salt and between houses.
    clear=Image.new("L",(W+1,H+1),255)
    for a,b in BASES:
        start=(a+6,b+5) if a<W/2 else (a-6,b-5)
        for town in TOWNS:
            ImageDraw.Draw(clear).line([start,town],0)
    return distance_transform_edt(clear)


# Four cars stand at the roadside in each flag town, at the same distances from the flag.
CARS = [dict(model="Landmark",variety=name,x=x,z=z,yaw=yaw,radius=ground.STREET_PROPS[name],size=1)
        for name,x,z,yaw in (
            ("Saloon",276,247,9),("PanelVan",303,306,51),("Saloon",273,316,147),("PanelVan",312,216,-109),
            ("Saloon",1004,777,9),("PanelVan",988,712,42),("Saloon",1046,767,70),("PanelVan",1045,786,99))]


def streets(plans):
    # Each centre has real rooms on both sides of the junction. Architecture
    # names go into the survey directly. Keep the parent lot for yard painting.
    radii=dict(Farm=3.7,Mill=4,Barn=4.3,Hangar=6.6,Cistern=2.2,Stores=1.7)
    # The foot blocker sets the doorstep. Long frontages keep their own pad for the corners.
    for name,p in plans.items():
        if p["lot"] in ("Farm","Mill") and p["x"]>radii[p["lot"]]:
            radii[name],_=ground.house_clearance(p["x"],p["z"])
        else:
            radii[name]=max(radii[p["lot"]],round(hypot(p["x"],p["z"])-1,1))
    landmarks=dict(ground.STREET_PROPS,SpiceStall=1.7,RugStall=1.7,SaltBench=1.4,ClockHall=3.5,Granary=3,
                   CourtWall=1.9,YardWall=3.6,KilnStack=1.8)
    props=[]
    def place(town,rows):
        for name,u,v,yaw in rows:
            x,z=town[0]+u,town[1]+v
            if name in landmarks:
                props.append(dict(model="Landmark",variety=name,x=x,z=z,yaw=yaw,radius=landmarks[name],size=1))
            else:
                model=name.removeprefix("Fallen ")
                props.append(dict(model=model,x=x,z=z,yaw=yaw,radius=radii[model],size=1))
                if model!=name: props[-1]["fallen"]=True
    # In Holdout both sides walk up to the wells. The farm at the far end of the lane, the farm and the mill on it turn
    # their windows off the two roads in, and a brick stack screens the gap between them. Over 160 battles
    # that took the collectors from 48 wins to 77, and the expected hits on the way in from 13 to .5, by the rule in
    # foundry.py's buildings(). Turning the mill alone moved 71 battles, so test again before any of them moves.
    place(WELLS,[("Inn",-12,7,0),("Schoolhouse",10,-10,180),("Cistern",-15,17,-45),
                 ("Cistern",-24,8,0),("Bakery",49,-9,-90),("Farm",-54,4,-130)])
    place(QUARRY,[("Smithy",10,-10,-90),("Tenement",-10,10,90),("Fallen Farm",-14,-9,180),
                  ("GoodsHall",22,-11,180),("Stores",13,8,0),("Stores",19,8,0)])
    # The market lies halfway between the two camps. Its southern half is the northern half turned round
    # the crossing, so neither army finds better rooms, walls or streets there.
    # Low benches fit under the two skewed arcade rails. Leave the canopies beside the arcades so their
    # frames clear the shop awnings.
    half=[
        ("GrandBazaar",-24,10,0),("SaltArcade",-10,16,5),("RugStall",-16,18,180),
        ("RugStall",-33,4,-90),("SpiceStall",-33,8,-90),("SpiceStall",-16,6,0),
        ("RugStall",-12,6,0),("SaltBench",-7,10,90),
        ("MerchantHouse",7,14,-90),("MerchantHouse",29,13,0),("SaltBench",34,9,90),
        ("SaltBench",5,8,90),("SaltBench",11,6,0),("RugStall",15,7,0),("SpiceStall",20,7,0),
        ("RugStall",25,7,0),("SpiceStall",17,11,-90),("RugStall",21,12,-90),
        ("SpiceStall",23,16,-90),("RugStall",11,21,135),("SpiceStall",14,18,-45),
        ("SaltArcade",-25,55,36),("MerchantHouse",-34,40,-144),("SaltArcade",-15,48,37),
        ("MerchantHouse",-25,34,-143),("SaltArcade",47,19,-33),("MerchantHouse",-42,20,-57),
        ("MerchantHouse",14,34,-9),("Drapers",-53,8,-3),("MerchantHouse",-54,21,178),
        ("SaltArcade",-91,-40,-4),("SaltBench",-63,4,6),("Drapers",-20,89,22),
        ("MerchantHouse",-14,58,-85),("MerchantHouse",6,66,2),("MerchantHouse",17,65,4),
        ("Printworks",39,45,-170),("MerchantHouse",20,45,-86),("SaltArcade",3,32,88),
        ("SaltArcade",39,27,49),("CustomsHouse",54,31,-44),("Cistern",8,51,-177),
        ("SaltBench",46,46,-165),("SaltBench",33,37,94),
        # Keep the crossroads open. The stalls turn into the side streets, and the yard walls
        # give each trading court a second approach.
        ("CourtWall",-18,30,141),("SpiceStall",-25,26,-41),("YardWall",7,39,-135),
        ("KilnStack",20,23,-6),("CourtWall",22,35,5),("RugStall",13,46,35),
        ("KilnStack",32,33,-74),("YardWall",-55,38,5),("SpiceStall",-43,10,91),
        ("CourtWall",-47,24,-93),("SaltBench",-45,35,-12),("SpiceStall",27,19,180),
        ("CourtWall",44,13,158)]
    twins=dict(GrandBazaar="Caravanserai",RugStall="SpiceStall",SpiceStall="RugStall")
    opposites={(MARKET[0]+u,MARKET[1]+v):(MARKET[0]-u,MARKET[1]-v) for _,u,v,_ in half}
    place(MARKET,half)
    place(MARKET,[(twins.get(name,name),-u,-v,(yaw+360)%360-180) for name,u,v,yaw in half])
    place(KILNS,[("Mill",-11,10,0),("Smithy",11,-10,180),("LoomWorks",-19,19,90),
                 ("Granary",10,13,0),("Granary",19,13,0),("Mill",-13,-9,180)])
    place(GATE,[("PostOffice",-11,10,5),("Tenement",10,-10,180),("ClockHall",20,-9,180),
                ("GoodsHall",-24,11,0),("Inn",22,9,0),("Stores",19,-17,180)])
    # Frontages along the first streets, road houses, dismantled sheds and the last stops before the pan.
    # The last figure is a smaller lot than the model's own.
    for name,x,z,yaw,*r in [
        ("Barn",347,803,4,4.2),("Barn",367,804,0),("Mill",395,845,69),("Mill",379,838,-110),("Mill",398,835,75),
        ("Farm",399,824,80),("Barn",384,820,-99,4.2),("Farm",401,813,84),("Mill",406,775,81),
        ("Barn",407,763,77,4.2),("Barn",394,748,-108,4.2),("Farm",370,780,97),("Farm",356,769,-103),
        ("Farm",371,769,43),("Mill",362,758,-139),("Barn",420,747,174,4.2),("Mill",426,763,-18),
        ("Barn",431,786,-162,4.2),("Barn",885,279,69,4.2),("Farm",869,272,-110),("Mill",895,206,85),
        ("Mill",878,204,-96),("Mill",883,183,-107),("Farm",837,236,-11),("Mill",847,237,-7),("Farm",858,238,-2),
        ("Barn",910,222,-179,4.2),("Barn",928,218,-167),("Farm",857,213,56),("Farm",847,204,-128),
        ("Farm",857,196,-152),("Farm",867,191,-153),("Farm",899,194,10),("Mill",924,243,-34),
        ("Mill",914,272,21),("Farm",909,259,-158),("Barn",924,267,36,4.2),("Barn",239,271,-7,4.2),
        ("Farm",242,256,-120),("Farm",250,272,-5),("Farm",311,275,-2),("Farm",313,259,178),
        ("Barn",321,276,-2,4.2),("Barn",267,226,-72,4.2),("Farm",285,221,108),("Mill",288,231,104),
        ("Mill",290,242,100),("Mill",277,285,-81),("Farm",296,292,109),("Barn",256,242,99),("Mill",239,244,180),
        ("Farm",251,304,-8),("Barn",254,288,173),("Farm",262,305,-3),("Farm",273,306,-2),("Farm",306,295,167),
        ("Farm",290,314,57),("Barn",950,765,-5),("Farm",953,748,175),("Farm",963,750,176),
        ("Barn",976,721,-45,4.2),("Barn",983,734,-73,4.2),("Barn",1000,730,106,4.2),("Farm",991,785,-78),
        ("Mill",997,806,-64),("Mill",1004,713,-176),("Barn",1015,729,-2),("Farm",1017,712,177),
        ("Farm",1040,734,85),("Farm",1024,741,-103),("Farm",1038,745,77),("Farm",1023,777,-77),
        ("Farm",1037,774,104),("Farm",957,782,-71),("Mill",974,782,143),("Barn",975,798,-15,4.2),
        ("Barn",237,118,7),("KilnStack",249,283,0)]:
        place((0,0),[(name,x,z,yaw)])
        if r: props[-1]["radius"]=r[0]
    # Drying floor on the west bank. Stacks line the loading spur above the relay.
    place((0,0),[
        ("DryingHall",422,405,-23),("Barn",407,387,-32),("Mill",451,382,171),("Farm",462,386,175),
        ("KilnStack",432,397,-21),("KilnStack",408,394,-22),("KilnStack",404,396,-22),
        ("KilnStack",414,388,-27),("SaltBench",413,414,-22),("Stores",452,373,-8),("Stores",457,375,-8),
        ("KilnStack",463,379,-9),("KilnStack",468,381,-9)])
    # West farm. The track splits the walled grove from the cistern court.
    place((0,0),[
        ("Farm",133,436,-42),("Farm",140,417,-135),("Farm",152,418,139),("Barn",157,427,51),
        ("CourtWall",127,431,48),("YardWall",131,444,48),("YardWall",138,450,-37),("YardWall",143,443,48),
        ("CourtWall",145,427,47),("CourtWall",153,433,51),("Cistern",150,428,45),("SaltBench",158,418,48),
        ("Stores",139,423,137)])
    # Quarry road inn. The arcade faces the fork, the lodging wing faces the water.
    place((0,0),[
        ("Caravanserai",261,617,-75),("Inn",253,593,-142),("SaltArcade",273,609,17),("Farm",271,622,110),
        ("Cistern",266,609,14),("SpiceStall",258,600,17),("RugStall",251,611,17),("SaltBench",274,617,16),
        ("SaltBench",277,613,16),("YardWall",264,596,-165),("YardWall",269,630,7),("CourtWall",247,603,15)])
    # Terrace farm. Two houses share the cistern just below the bend.
    place((0,0),[
        ("Farm",536,641,36),("Farm",519,623,-146),("Farm",532,614,-137),("Mill",559,620,42),
        ("Cistern",531,621,-143),("CourtWall",528,625,-143),("YardWall",519,631,35),
        ("YardWall",512,609,-148),("YardWall",554,639,185),("CourtWall",540,636,42),
        ("SaltBench",522,618,-145)])
    # Abandoned end of the kiln road. The inhabited row steps back from the old pen.
    place((0,0),[
        ("Fallen Farm",666,224,-166),("MerchantHouse",687,229,82),("Farm",661,236,-97),("Farm",667,248,-97),
        ("YardWall",658,227,8),("YardWall",653,237,-83),("CourtWall",669,232,-95),("Stores",686,221,-175),
        ("KilnStack",681,238,83)])
    # The caravan halt. The covered stalls follow the turn into the workers’ quarter.
    place((0,0),[
        ("Caravanserai",839,363,-24),("Inn",847,341,163),("MerchantHouse",854,366,66),("Mill",860,353,156),
        ("Cistern",853,352,-22),("SpiceStall",847,349,156),("RugStall",851,348,156),("RugStall",855,348,156),
        ("SaltBench",848,367,-23),("SaltBench",844,370,66),("Stores",835,371,-16)])
    # East salt stores. Loading bays on opposite corners leave the crossing clear.
    place((0,0),[
        ("GoodsHall",825,643,-104),("Farm",828,655,-102),("Mill",851,624,80),("GoodsHall",858,609,79),
        ("KilnStack",821,656,80),("KilnStack",815,646,80),("KilnStack",815,641,80),("SaltBench",834,642,80),
        ("KilnStack",850,614,80),("KilnStack",856,620,80),("KilnStack",860,622,80),("Stores",865,627,80)])
    # The high farm. A three-sided yard tucked into the lee of the ridge.
    place((0,0),[
        ("Barn",1042,449,92),("Mill",1013,440,-90),("Farm",1015,429,-178),("Farm",1024,431,89),
        ("YardWall",1011,448,3),("YardWall",1021,446,0),("YardWall",1004,440,-85),("CourtWall",1026,441,92),
        ("CourtWall",1024,424,179),("Cistern",1021,437,0),("SaltBench",1005,452,-3),("Stores",1039,443,85)])
    # The broken lane. Two shells remain between the occupied ends of the row.
    place((0,0),[
        ("Farm",1159,604,136),("Fallen Farm",1149,617,-41),("Fallen Farm",1149,595,179),("Mill",1135,608,-39),
        ("YardWall",1157,596,139),("YardWall",1143,611,138),("CourtWall",1141,617,54),
        ("Stores",1143,593,-110),("KilnStack",1163,609,50)])
    # Gate road inn. Keep the forecourt open to the camp approach.
    place((0,0),[
        ("Caravanserai",1037,904,-116),("Inn",1073,907,136),("Farm",1045,895,-61),
        ("Cistern",1038,894,0),("RugStall",1041,890,-174),("SpiceStall",1044,887,-174)])
    # Old post road. The surviving mill turns in toward the former yards.
    place((0,0),[
        ("Fallen Mill",786,854,-166),("Mill",795,844,-77),("Farm",811,850,-174),("Fallen Farm",821,844,100),
        ("YardWall",809,842,-87),("CourtWall",789,847,-76),("CourtWall",819,851,10),("Stores",799,851,-171),
        ("KilnStack",815,842,88)])
    # West lodging court.
    place(MARKET,[
        ("Inn",-89,26,0),("MerchantHouse",-89,15,-80),("MerchantHouse",-89,4,-85),
        ("Bakery",-89,-13,-91),("SaltArcade",-70,10,1),("MerchantHouse",-66,20,165),
        ("SaltArcade",-69,-8,-178),("Cistern",-98,-5,-90),
        ("Bakery",-85,36,-25),("SaltArcade",-56,57,-6),("MerchantHouse",-72,55,-7),
        ("GoodsHall",-90,55,-8),("Stores",-91,39,171),("Stores",-98,38,171),
        ("SaltArcade",-106,29,79),("MerchantHouse",-106,17,83),("MerchantHouse",-105,5,87),
        ("Drapers",-105,-9,84),("SpiceStall",-99,32,90),("RugStall",-99,23,90),
        ("SpiceStall",-98,18,90),("RugStall",-99,13,90),("SaltBench",-98,8,90),
        ("Fallen Farm",-124,8,-93)])
    # North terraces.
    place(MARKET,[
        ("Bakery",44,63,58),("SaltArcade",60,62,20),("MerchantHouse",77,61,-60),
        ("Tenement",69,53,27),("SpiceStall",54,43,0),("RugStall",59,42,0)])
    # East warehouse yard.
    place(MARKET,[
        ("SaltArcade",77,10,1),("SaltArcade",88,11,-15),("MerchantHouse",100,18,-49),
        ("GoodsHall",125,24,103),("GoodsHall",126,40,86),("Smithy",116,61,40),
        ("Tenement",131,9,116),("MerchantHouse",106,28,-77),("Stores",97,10,-31),
        ("Stores",110,6,135),("Stores",92,18,-30),
        ("Drapers",75,-12,92),("SaltArcade",83,-13,-88),("MerchantHouse",81,-38,-90),
        ("MerchantHouse",69,-40,166),("Bakery",76,-50,-14),("MerchantHouse",100,-9,92),
        ("GoodsHall",102,-23,91),("GoodsHall",103,-40,92),("Farm",112,-57,166),("Mill",120,-39,-16),
        ("Barn",130,-36,-19),("Barn",122,-59,164),("Fallen MerchantHouse",91,-65,169)])
    # South dyers' yards.
    place(MARKET,[
        ("Bakery",-33,-73,139),("Tenement",-48,-61,-179),("MerchantHouse",-60,-61,180),
        ("GoodsHall",-69,-73,122),("Fallen MerchantHouse",-80,-62,-104),("SaltArcade",7,-70,-170),
        ("MerchantHouse",18,-71,-179)])
    # Water carriers and farmsteads.
    place(WELLS,[
        ("Creamery",40,-9,178),("Farm",42,-19,-60),("Farm",33,-28,-36),
        ("Barn",23,-35,-24),("Farm",15,-41,-18),("Mill",66,12,85),
        ("Bakery",66,26,25),("Farm",46,21,-118),("Cistern",38,20,-125),
        ("Cistern",31,19,-2),("Farm",-20,23,177),("Farm",-44,17,159),
        ("Farm",-55,-13,171),("Barn",-60,-27,22),("Farm",-74,-18,170),
        ("Barn",-57,-49,-177),("Farm",-68,-48,-158),("Cistern",-48,-31,-19),
        ("Farm",-78,19,-38),("Lodge",-39,48,-55),("Farm",-26,57,-124),
        ("Farm",-25,67,-125),("Barn",31,64,-23),("Farm",45,69,-20)])
    # Hill housing, ore sheds and old pits.
    place(QUARRY,[
        ("Tenement",-25,26,173),("Tenement",-36,26,174),("Tenement",-47,24,163),
        ("Inn",-59,13,107),("Tenement",-28,43,-7),("Tenement",-42,42,-7),
        ("Bakery",-57,41,-68),("Mill",17,54,-159),("Mill",26,49,-130),
        ("Printworks",28,34,-95),("Farm",28,22,-88),("Mill",29,12,-85),
        ("GoodsHall",49,24,91),("Smithy",47,37,84),("Barn",43,52,66),
        ("Fallen Mill",-45,-43,33),("Fallen Smithy",-64,-53,-128),("GoodsHall",-45,-67,-167),
        ("Smithy",-30,-67,-178),("Barn",0,-66,180),("Stores",-37,-45,9),
        ("Stores",-34,-49,5),("Fallen Barn",46,-22,-44),("Cistern",-13,-27,13)])
    # Weavers' row and brick yards.
    place(KILNS,[
        ("Tenement",-31,24,-173),("Tenement",-42,25,-174),("Tenement",-53,24,165),
        ("Drapers",-64,15,130),("Inn",-63,1,-14),("Bakery",-48,52,8),
        ("Farm",-46,43,2),("LoomWorks",-62,42,-22),("Farm",-82,13,-81),
        ("Mill",-82,-2,-98),("Mill",-44,-15,-90),("Barn",22,-24,-82),
        ("Granary",24,-34,-82),("Mill",42,-28,98),
        ("Smithy",54,-21,-36),("Mill",65,-18,-129),("GoodsHall",32,-54,180),
        ("GoodsHall",48,-52,155),("Mill",59,-42,147),("Stores",18,-51,52),
        ("Stores",23,-55,46),("Fallen Mill",43,-75,173),("Barn",67,14,142),
        ("GoodsHall",63,35,-42)])
    # Customs houses and coach yards.
    place(GATE,[
        ("Tenement",64,43,12),("Tenement",53,44,10),("Drapers",46,52,-2),
        ("Bakery",21,46,-74),("Farm",28,56,122),("Printworks",50,-6,162),
        ("Inn",70,-7,86),("MerchantHouse",69,-25,99),("Mill",61,-41,141),
        ("SaltArcade",61,22,-168),("GoodsHall",-80,-19,-109),("GoodsHall",-72,-34,-118),
        ("Inn",-62,-15,-111),("Farm",-55,-26,61),("Barn",-39,-42,43),
        ("Smithy",-31,-35,-32),("Farm",-60,7,-7),("Barn",-70,39,-59),
        ("Farm",-55,54,-40),("Mill",-12,48,-172),("Stores",-46,-20,175),
        ("Stores",-48,-16,175),("Cistern",50,-18,-86)])
    # The exchange faces the north terraces and the kilns flank the pan.
    place(MARKET,[("SaltExchange",-9,72,3),("DryingHall",32,-78,-176)])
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
    place(MARKET,[
        ("CourtWall",-75,5,90),("KilnStack",-73,20,8),("SaltBench",-69,34,-6),
        ("KilnStack",69,-5,-4),("KilnStack",79,18,25),("CourtWall",83,6,177)])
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
        ("Bakery",-5,11,-59),("Farm",10,-9,147),("YardWall",-15,4,-38),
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
        ("Barn",-10,8,-33),("Bakery",5,-11,137),("YardWall",-4,15,-33),
        ("SaltBench",-18,1,55),("YardWall",15,-4,155),("SaltBench",-4,-12,-110)])
    # An inn covers the north approach. Leave a way around the well on either side.
    place(WELLS,[
        ("Inn",-22,49,-13),("CourtWall",-9,28,173),("CourtWall",-6,44,-139),
        ("CourtWall",-36,12,90),("SaltBench",-38,20,0),("CourtWall",-26,-9,-96),
        ("SaltBench",-51,-21,5),("SaltBench",37,26,-52),
        ("CourtWall",19,11,-84),("CourtWall",23,14,-90)])
    # Break up the open haul yard and give the west path a ruined flank.
    place(QUARRY,[
        ("SaltBench",-22,8,10),("CourtWall",-9,17,-92),("KilnStack",12,46,-15),
        ("YardWall",-2,59,5),("KilnStack",24,-20,4),("CourtWall",15,-48,-94),
        ("YardWall",-46,-29,92),("Fallen Bakery",-54,-8,-23),("KilnStack",-48,-20,38),
        ("CourtWall",-4,-28,-92),("KilnStack",44,-9,120)])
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
        ("Lodge",39,41,2),("CourtWall",-26,-10,1),("YardWall",-34,32,64),
        ("Stores",-40,30,-38),("SaltBench",-46,33,-40),("CourtWall",-25,-5,90),
        ("Stores",-4,41,3),("SpiceStall",30,29,179),("SaltBench",12,13,108),
        ("CourtWall",40,24,-36),("Stores",29,-9,179),("CourtWall",38,-8,3),
        ("KilnStack",28,-30,92),("SaltBench",-36,-17,179)])
    # The drying sheds and the line of stores behind them.
    place((0,0),[
        ("Farm",445,437,-167),("Farm",459,437,-175),("Cistern",470,438,174),("GoodsHall",449,457,13),
        ("Farm",466,454,-8),("Cistern",477,455,-18),("Smithy",486,462,-20),("GoodsHall",501,470,-27),
        ("Smithy",514,477,-40),("Smithy",525,484,-28),("Farm",471,464,176),("Drapers",440,482,2),
        ("Farm",501,492,-25),("SaltBench",510,495,-23),("Farm",517,501,-16)])
    # Cisterns and terraces below the northern escarpment.
    place((0,0),[
        ("Creamery",551,668,-140),("SaltArcade",559,659,-135),("SaltArcade",566,649,-139),
        ("Farm",578,640,-149),("Bakery",596,630,-167),("Farm",613,628,-170),("Farm",626,627,-172),
        ("Tenement",638,625,-166),("Lodge",652,618,136),("Farm",660,607,-113),("Drapers",666,593,-99),
        ("Tenement",555,691,46),("Barn",563,681,44),("Cistern",571,673,42),("Inn",577,668,95),
        ("Bakery",586,658,84),("Drapers",601,650,13),("Tenement",614,649,7),("Schoolhouse",627,645,11),
        ("Saloon",647,641,23),("Farm",657,638,29),("Tenement",667,629,42),("MerchantHouse",675,616,64),
        ("Drapers",555,647,-149),("Inn",566,632,-145),("Farm",586,620,-156),("Cistern",597,621,-163),
        ("SaltArcade",615,616,-167),("Cistern",629,613,-169),("Bakery",639,608,-138),
        ("Stores",649,600,-114),("YardWall",647,589,-83),("Barn",569,697,35),("CourtWall",577,681,43),
        ("Barn",592,674,40),("Granary",598,663,34),("Farm",613,661,10),("Inn",630,659,12),
        ("CourtWall",648,651,12),("Drapers",660,650,30),("CourtWall",687,610,81)])
    # East salt workers' road and the yard behind the arcades.
    place((0,0),[
        ("Farm",787,554,-153),("Tenement",798,548,-160),("SaltBench",827,550,179),
        ("Lodge",836,548,159),("SaltArcade",679,603,-31),("Bakery",801,567,-11),("SaltBench",810,562,5),
        ("Farm",818,566,-1),("Farm",831,565,-153),("Fallen Farm",830,585,42),("Farm",840,581,27)])
    # Founders' row, then the brick kilns and their dismantled cottages.
    place((0,0),[
        ("Printworks",782,406,-147),("Smithy",793,402,-159),("PanelVan",805,400,-82),
        ("Fallen Barn",815,400,-172),("Barn",827,396,-153),("Stores",838,391,-145),("Fallen Bakery",845,382,-118),
        ("Bakery",862,375,-109),("MerchantHouse",741,445,-13),("Bakery",754,445,25),
        ("Smithy",766,440,24),("Tenement",786,427,33),("Printworks",801,419,14),
        ("PanelVan",811,415,91),("Fallen Printworks",820,418,5),("LoomWorks",835,419,20),("Fallen Farm",856,399,38),
        ("Farm",865,393,29),("GoodsHall",878,388,28),("Stores",804,387,-179),("Tenement",818,383,-178),
        ("Stores",832,382,-147),("Stores",796,436,35),("PanelVan",808,429,98),("Lodge",850,425,68),
        ("Barn",865,413,29),("Tenement",875,403,36),("Smithy",740,376,-38),("Lodge",726,365,-46),
        ("KilnStack",728,359,-48),("Fallen Mill",702,325,-61),("Barn",785,461,83),("Mill",787,449,84),
        ("CourtWall",785,439,88),("Mill",772,377,128),("Fallen Farm",748,356,135),("KilnStack",740,350,132),
        ("Barn",737,342,134),("Mill",715,309,121),("KilnStack",745,391,-47),("KilnStack",728,375,-44),
        ("Mill",718,372,-51),("Mill",695,344,-49),("Barn",798,457,86),("Barn",783,370,123),
        ("Barn",737,317,134),("Farm",687,425,-111),("LoomWorks",690,410,-130),
        ("YardWall",700,406,-137),("Barn",712,395,-146),("Fallen Smithy",731,384,-146),("Farm",751,345,-111),
        ("Farm",716,414,32),("Farm",762,371,74),("Barn",766,359,78),("Lodge",772,347,18),
        ("Farm",701,386,-147),("Farm",780,357,71)])
    # Quarry road and the far customs post.
    place((0,0),[
        ("Barn",504,671,-172),("Lodge",517,663,-101),("YardWall",525,660,-134),("Lodge",530,652,-72),
        ("MerchantHouse",483,687,-32),("Lodge",499,692,-31),("Inn",510,688,-33),("Fallen Farm",525,684,26),
        ("Lodge",472,703,-22),("Lodge",493,706,-27),("Stores",502,700,8),("Lodge",514,706,10),
        ("Farm",527,695,30),("DryingHall",873,592,34),("Farm",881,569,68),("GoodsHall",888,556,89),
        ("SaltArcade",885,542,89)])
    # South stopping place and the western cloth market.
    place((0,0),[
        ("Lodge",474,376,-81),("Farm",501,556,107),("Farm",508,564,161),("RugStall",516,567,-179),
        ("Bakery",523,563,-110),("Tenement",482,554,-78),("Farm",486,565,-66),("RugStall",497,574,-37),
        ("Saloon",474,564,14)])
    # Unloading courts on the dry banks near the crossings.
    place((0,0),[
        ("DryingHall",495,526,22),("PanelVan",509,534,70),("Granary",493,509,192),
        ("YardWall",502,506,-19),("SaltBench",509,509,25),("Lodge",435,506,-77),
        ("PanelVan",437,491,24),("DryingHall",772,500,165),("GoodsHall",785,516,65),
        ("Farm",786,489,160),("Saloon",750,499,9),("SaltBench",764,513,-8),("RugStall",775,531,30),
        ("YardWall",780,542,86),("Saloon",854,536,151),("Lodge",862,528,50),("Cistern",852,526,24),
        ("Stores",855,545,42)])
    # Water stops behind the northern tenements.
    place((0,0),[
        ("Inn",602,606,91),("CourtWall",611,606,99),("PanelVan",577,627,118),("SaltBench",655,586,65),
        ("Lodge",694,621,-77),("CourtWall",701,628,182)])
    # South farm exit and the end of the market lanes.
    place((0,0),[
        ("Farm",500,315,92),("Cistern",491,313,22),("Lodge",485,305,90),("YardWall",490,322,-10),
        ("Stores",504,305,91),("PanelVan",466,370,109),("Stores",534,333,19),("Lodge",623,428,-98),
        ("SaltBench",613,424,-33),("CourtWall",708,443,91),("RugStall",596,594,180)])
    lots=[]
    for p in props:
        lot=p.copy()
        if plan:=plans.get(p["model"]):
            lot["model"]=plan["lot"]
            if p["radius"]>radii[plan["lot"]] or plan["x"]>p["radius"]:
                lot["half"]=(plan["x"],plan["z"])
        lots.append(lot)
    return lots,props,opposites


def blocks_alley(x,z,r):
    u,v=x-MARKET[0],z-MARKET[1]
    if hypot(u,v)>MARKET_RADIUS+r: return False
    for a,b in BASES+FLANKS:
        dx,dz=a-MARKET[0],b-MARKET[1]
        if dx*u+dz*v>0 and abs(dx*v-dz*u)/hypot(dx,dz)<=r+1: return True
    return False


def pad_gap(p,points):
    w,d=p["half"]
    yaw=radians(p["yaw"])
    c,s=cos(yaw),sin(yaw)
    u,v=(points-(p["x"],p["z"])).T
    return np.hypot(np.maximum(0,abs(c*u-s*v)-w),np.maximum(0,abs(s*u+c*v)-d))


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
            if p["model"] in ("Farm","Mill"):
                # The projecting ends can reach a bend or a path even with the door well clear.
                assert all(pad_gap(p,line.data).min()>w+.5 for w,line in lanes), ("Frontage in road",p)
                assert pad_gap(p,trail.data).min()>.55, ("Footpath crosses frontage",p)
            else:
                assert margin[i]>hypot(*p["half"])+1, ("Hall corner too close to road",p)
        assert all(hypot(x-a,z-b)>r+APRON for a,b in BASES+FLANKS), ("Blocked camp",p)
        assert not blocks_alley(x,z,r), ("Blocked market alley",p)
        for q in lots[:i]:
            assert hypot(q["x"]-x,q["z"]-z)>q["radius"]+r+.5, ("Overlapping lots",p,q)
    for a,b in TOWNS:
        count=sum(1 for p in lots if p["model"] in ("Barn","Farm","Mill","Hangar") and not p.get("fallen") and
                  hypot(p["x"]-a,p["z"]-b)<=20)
        assert count>=2, (a,b,count)
        print((a,b),count,"garrisons in flag")


def relief(rng,x=X,z=Z):
    field=ground.rolling(rng,x,z)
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
        (822,122,57,74,-.27,15),(711,59,61,84,.76,18),
        # Out of reach, on the horizon.
        (-262,402,83,121,.37,17),(-451,836,122,74,-.52,19),(-338,-134,96,63,.44,13),(172,-268,104,58,-.61,16),
        (655,-331,72,109,.28,18),(1128,-243,129,66,.55,15),(1571,-96,71,103,-.36,17),(1512,498,89,58,.63,14),
        (1693,812,104,131,-.42,19),(1467,1183,77,92,.31,15),(938,1287,118,61,-.57,18),(412,1339,68,97,.46,14),
        (-93,1262,99,71,-.33,17),(-602,221,91,113,.26,18),(1884,297,86,127,.39,18)]:
        r=basin(a,b,length,width,lean)
        stack=.32*ease(1.65-r)+.36*ease((1.12-r)*2.8)+.32*ease((.72-r)*3.5)
        bed=np.maximum(bed,high*stack)
    # Windward ramps have a long run-up and short, steep slip faces. Break
    # each train over a shoulder before the next crest appears.
    dune=ease(np.maximum.reduce([(285-z+.31*(620-x))/166,(z-730+.3*(x-640))/168,
                                 (328-x+84*swell)/182,(x-975+84*swell)/189]))
    dune*=1-ease(bed/6)
    phase=(x*.53+z+22*swell+7*fold+11*np.sin(x*.041+z*.013))/47
    ridge=dune*ease(1-abs(phase%1-.7)/np.where(phase%1>.7,.3,.7))
    h=4.9+1.9*swell+.7*fold+.28*cut
    h+=bed*(1+.056*cut+.038*chip)+(4.2+2*swell)*ridge
    h+=(1.6+.08*cut-h)*ease((1.42-pan)*2.2)
    return h,salt,dune,ridge,pan


def grade(h):
    lanes,_=ground.roadmask(SPAN,ROADS)
    verge=distance_transform_edt(np.asarray(lanes)==0)[NORTH-H:NORTH+1,32:33+W][::-1].astype("f")
    # Cut through the narrow spurs and grade the passes, preserving the
    # exposed walls beyond the shoulders instead of smoothing the whole map.
    roadbed=gaussian_filter(h,23)
    h=h+(np.minimum(roadbed,7.5)-h)*ease((28-verge)/23)
    for a,b in BASES+TOWNS:
        home=(a,b) in BASES
        apron=64 if home else 60
        d=np.hypot(X-a,Z-b)
        h+=((5.5 if home else h[b,a])-h)*ease(1-(d-apron)/(58 if home else 31))
    return np.round(h,2),verge


def scatter_mask(lots,verge):
    clear=verge>4
    for p in lots:
        a,b=p["x"],p["z"]
        margin=(hypot(*p["half"]) if "half" in p else p["radius"])+3
        reach=ceil(margin)
        area=np.s_[b-reach:b+reach+1,a-reach:a+reach+1]
        clear[area] &= np.hypot(X[:,area[1]]-a,Z[area[0]]-b)>margin
    return clear


def scatter(lots,h,verge,salt,walk,rng):
    # Coppices survive around the two watered settlements. Elsewhere the
    # windbreaks diminish to thorn, dry bunchgrass, and loose caprock.
    clear=scatter_mask(lots,verge)&(salt<.31)
    for a,b in BASES+SITES+TOWNS+FLANKS:
        clear &= np.hypot(X-a,Z-b)>(69 if (a,b) in BASES else APRON if (a,b) in FLANKS else 13)
    groves=np.zeros_like(h)
    for a,b,w,l in [(241,302,24,57),(322,239,34,22),(269,217,23,34),(934,779,47,16),
                    (1043,717,22,46),(662,547,23,13),(214,489,19,32),(1094,512,24,42)]:
        groves+=np.exp(-((X-a+.3*(Z-b))/w)**2-((Z-b)/l)**2)
    clusters=noise(rng,W+1,H+1,42,36)+noise(rng,W+1,H+1,123,97)*.62
    slope=np.hypot(*np.gradient(h))
    props=[]
    for i in range(46000):
        rnd=ground.dice("ground",i)
        a,b=rnd.randrange(4,W-3),rnd.randrange(4,H-3)
        if not clear[b,a] or blocks_alley(a,b,3): continue
        grove=groves[b,a]
        growth=clusters[b,a]
        variety=None
        if walk[b,a]>LANE and grove+.21*growth>.37 and rnd.random()<.58:
            model=ground.shape(rnd,"Maple" if growth<.6 else "Poplar")
        elif walk[b,a]>LANE and growth+.69*slope[b,a]>.78 and h[b,a]>5:
            model="Stone"
            variety=rnd.choice(["Ledge","Scree",None])
        elif grove+growth>.71 and slope[b,a]<.25:
            model=ground.shape(rnd,"Sapling" if rnd.random()<.2 else "Hawthorn")
        elif slope[b,a]<.22 and rnd.random()<.06+.25*grove+.14*growth:
            model="Tuft"
        else: continue
        size=(.48,.82) if model.startswith(TREES) else (.56,1.03)
        p=dict(model=model,x=a,z=b,size=round(rnd.uniform(*size),2),yaw=rnd.randrange(360),
               radius=-1 if model=="Tuft" else 0)
        if variety: p["variety"]=variety
        props.append(p)
        if model!="Tuft": clear[b-3:b+4,a-3:a+4]=False

    return props


def shore(pan,h,rng):
    """Metres inside the edge of the salt, for the picture alone. Scatter and grading keep the plain basins."""
    down=np.gradient(gaussian_filter(pan,3))
    fall=np.hypot(*down)+1e-6
    def cells(size):
        return noise(rng,W+1,H+1,round(W/size),round(H/size))
    # Brine creeps out along each rill and blown sand comes back in between.
    # Smear the noise down the shore, so both leave tongues instead of blots.
    grain=1.1*cells(9)+.7*cells(21)
    tongue=np.zeros_like(pan)
    z,x=np.mgrid[:H+1,:W+1].astype("f")
    for way in (-1,1):
        at=[z.copy(),x.copy()]
        for _ in range(16):
            step=[map_coordinates(d/fall,at,order=1,mode="nearest") for d in down]
            for a,d in zip(at,step): a+=way*1.6*d
            tongue+=map_coordinates(grain,at,order=1,mode="nearest")/32
    inside=(.98-pan)*82+46*tongue+17*cells(47)+5*cells(15)+2.5*cells(5)
    # Thin crust still flowers in the odd hollow beyond the lake.
    pocket=16*cells(26)+7*cells(7)-15-.35*np.maximum(0,-inside-12)
    return np.maximum(inside,np.minimum(pocket,3))-9*np.maximum(0,h-2.1)


def crust(inside,rng,unit):
    """Cover of salt from its metres inside the shore. It lies whole in the middle and breaks up plate by plate."""
    # Jittered polygons, with a raised white lip and a darker seam where
    # neighbouring crystals meet. Near the shore each plate holds or crumbles.
    salt=ease((inside-13)/20)
    y,x=np.nonzero(inside>-14)
    points=np.column_stack([x,y]).astype("f")/(unit*4.2)
    seeds=np.mgrid[:int(points[:,0].max())+3,:int(points[:,1].max())+3].reshape(2,-1).T
    (a,b),plate=(v.T for v in cKDTree(seeds+rng.uniform(-.46,.46,seeds.shape)).query(points,k=2))
    gap=b-a
    hold=inside[y,x]/32+.45-rng.uniform(0,1,len(seeds))[plate[0]]
    flake=ease(hold*4+.5)*ease(gap*5-.25+hold)*(.62+.3*ease(hold*1.5))
    salt[y,x]=np.maximum(salt[y,x],flake)
    salt[y,x]*=.92+.09*np.exp(-((gap-.13)*9)**2)-.34*np.exp(-(gap*12)**2)
    return salt


def salt_beds(tint,x,z,salt,grain,wash):
    # Old settling beds leave parallel bands of iron and salt in the dry pans.
    for a,b,cols,rows,angle in [(481,428,3,2,6),(512,442,2,2,28),(483,504,1,3,15),
                                (692,592,3,2,-5),(781,593,2,3,-23),(807,527,2,3,22)]:
        area=np.ix_(abs(z[:,0]-b)<30,abs(x[0]-a)<30)
        dx,dz=x[0,area[1]]-a,z[area[0],0]-b
        c,s=cos(radians(angle)),sin(radians(angle))
        u=dx*c+dz*s+cols*6
        v=dz*c-dx*s+rows*4
        d=np.minimum.reduce([u,cols*12-u,v,rows*8-v])
        wear=.26*wash[area]+.14*grain[area]
        lip=np.minimum(6-abs(u%12-6),4-abs(v%8-4))+wear
        stain=.065*np.sin(4*np.floor(u/12)+2*np.floor(v/8))+.09*wash[area]
        colour=rgb("e3bea3")*(1+stain+.15*ease(2-abs(lip-1)*3))[:,:,None]
        colour+=(rgb("95694a")-colour)*ease(1.7-lip*2.7)[:,:,None]
        tint[area]+=(colour-tint[area])*(ease(d+.45+wear)*salt[area]*.84)[:,:,None]


def limestone(u,v):
    def court(a,b,w,h,cut):
        dx,dz=abs(u-a)-w,abs(v-b)-h
        return np.maximum(np.maximum(dx,dz),dx+dz+cut)
    return np.minimum.reduce([court(0,0,34,19,6),court(44,36,18,10,7),court(-28,-37,12,9,4)])


def market_surface(lots,plans,streets):
    """Include the west approach visible from the hall, at 2.9 cm per texel."""
    metres,n=120,4096
    rng=np.random.default_rng(8149)
    axis=(np.arange(n,dtype="f")+.5-n/2)*(metres/n)
    x,z=axis[None,:],-axis[:,None]
    def grain(cells):
        return noise(rng,n,n,round(cells*metres/80))

    # Mortar follows the courses on the survey. Chips eat further into the
    # arrises at broken corners. Each slab settles at its own angle.
    weather=.63*grain(33)+.45*grain(116)+.34*grain(274)
    grit=grain(869)
    u=x*.72+.5*np.floor(z)
    dx,dz=u%1-.5,z%1-.5
    edge=np.minimum((.5-abs(dx))/.72,.5-abs(dz))
    corner=ease((abs(dx)+abs(dz)-.79)*6)
    wear=grain(437)+.61*grit+.4*weather
    edge-=.023*wear+(.084+.066*wear)*corner
    joint=ease((.057-edge)/.046)
    row,col=np.floor(z).astype(int),np.floor(u).astype(int)
    lot,tx,tz,scar,angle=rng.uniform(-1,1,(5,metres,metres+2)).astype("f")[:,row,col]
    fault=abs(dx*np.cos(angle*np.pi)+dz*np.sin(angle*np.pi)+.27*tx+.056*wear)
    crack=ease((.04-fault)*29)*ease((abs(scar)-.87)*11)
    pore=ease((grit+.4*weather-.58)*4)
    stone=.52+.088*lot+.15*weather+.086*grit-.36*joint-.23*crack-.11*pore
    sunken=ease((abs(scar)-.86)*8)*ease(1.1-.85*weather)
    height=.73+.084*(lot+dx*tx+dz*tz)+.047*wear-.39*joint-.23*crack-.069*pore-.24*sunken

    # Lost flags and sunken fragments follow the edge of the road. Sand
    # buries one side of the fracture before reaching the intact surface.
    def street(channel,u,v):
        coords=np.broadcast_arrays(SPAN/2-.5-v,SPAN/2-.5+u)
        return map_coordinates(streets[:,:,channel],coords,order=1,prefilter=False)
    lane=street(0,x,z)*8-3
    cx,cz=x-dx/.72,z-dz
    curb=np.maximum(street(0,cx,cz)*8-3,limestone(cx,cz))
    margin=ease((curb+2.18)*.56)
    laid=(curb+.33*lot<.08)&(scar>.41*margin-1)
    broken=margin*ease((fault-.27+.15*wear+.13*lot)*14)
    height-=.32*broken+.158*margin*(1-lot)
    stone-=.16*broken+.074*margin
    del cx,cz,curb,broken,tx,tz,dx,dz,edge,corner,fault,row,col,angle,sunken,crack,pore,lot,scar,u

    # Dry fines drift against actual walls and the feet of the two stall types.
    distance=np.full_like(stone,4.)
    for prop in lots:
        cx,cz=prop["x"]-MARKET[0],prop["z"]-MARKET[1]
        if max(abs(cx),abs(cz))>metres/2+12: continue
        plan=plans.get(prop["model"])
        if plan:
            w,h=plan["x"],plan["z"]
        elif prop.get("variety") in ("RugStall","SpiceStall"):
            w,h=1.58,1.37
        else:
            continue
        cells=np.flatnonzero(abs(axis-cx)<hypot(w,h)+4)
        rows=np.flatnonzero(abs(-axis-cz)<hypot(w,h)+4)
        a,b=x[:,cells]-cx,z[rows,:]-cz
        yaw=radians(prop["yaw"])
        c,s=cos(yaw),sin(yaw)
        du,dv=abs(c*a-s*b)-w,abs(s*a+c*b)-h
        if not plan:
            du,dv=abs(du),abs(dv)
        area=np.ix_(rows,cells)
        distance[area]=np.minimum(distance[area],np.hypot(du.clip(0),dv.clip(0)))
    bank=ease(1-distance*.95+.32*weather+.17*grit)
    # Fines ride over the lower arrises before crossing an intact slab.
    # Wind leaves scour tails and a sharp slip face on the lee side.
    drift=noise(rng,n,n,47,156)
    bed=.363+.142*weather+.082*drift+.054*grit+.28*bank+.16*ease(lane+1.6)
    # Sand crosses the slab grid. Vary its reach from bare kerb to three
    # buried courses, following wind-scoured channels along the road.
    wind=grain(13)
    shore=np.maximum(lane,limestone(x,z))
    reach=shore+1.23+1.17*wind+.89*drift+.72*weather+.18*grit
    banked=ease(.5+reach*.67)
    bed+=.19*ease((shore+2.18)*.56)*banked
    paving=laid*ease((height-bed-.27*banked)*13+.5)*ease(.48-reach*3.1)
    # Keep the sand surface almost flush beside a buried edge.
    bed+=laid*banked*ease(1-.42*abs(reach))*np.maximum(0,height-bed)
    del banked,shore,reach
    gravel=grit+.53*grain(1207)+.37*weather
    pebble=ease((gravel-.72)*4)
    sand=.53+.183*gravel+.13*weather+.092*drift-.08*bank
    # Ripples survive only on loose sand. Turn them at verges and walls,
    # with a finer crosswind pattern on the other side of the wind break.
    curl=5*grain(21)+1.4*drift+3.1*ease(1+lane*.42)+4.8*ease(1-distance*.46)
    ripples=np.zeros_like(height)
    for phase,patch in ((13*z+4*x+curl,wind), (16*z-11*x-curl,-wind)):
        ripples+=np.sin(phase+.58*np.sin(phase))*ease((patch-.23)*2.65+.42*weather)
    ripples*=ease(-lane*.7)*ease(.57+.87*weather)
    rock=grain(388)+.3*gravel+.44*grain(27)
    stones=ease((rock-.827)*5)
    bed+=.088*ripples+.34*stones
    sand+=.093*ripples-.32*stones+.16*ease((rock-1.11)*8)
    del phase,patch,ripples,stones,rock,gravel,bank,curl

    # Short walks from market doors to the stalls. Press the toe and heel
    # separately into loose sand. The slab coverage hides tracks on stone.
    for (a,b),(c,d) in (((-28,8),(-34,4)),((-26,16),(-13,19)),((-46,19),(-36,8)),
                        ((-33,11),(-17,22)),((-41,6),(-39,17)),((4,10),(19,6))):
        length=hypot(c-a,d-b)
        tx,tz=(c-a)/length,(d-b)/length
        for i,t in enumerate(np.arange(0,length,.7)):
            shift=.103*(-1)**i+.16*sin(.7*t)+rng.normal(0,.026)
            dx=x-(a+t*tx-shift*tz)
            dz=z-(b+t*tz+shift*tx)
            rows,cols=np.flatnonzero(abs(dz)<.21),np.flatnonzero(abs(dx)<.21)
            u,v=dx[:,cols],dz[rows,:]
            along,across=tx*u+tz*v,tz*u-tx*v
            sole=np.minimum(np.hypot((along-.049)/.102,across/.066),
                            np.hypot((along+.102)/.052,across/.053))
            mark=ease((1.26-sole)*2.2)*rng.uniform(.55,1)
            bed[np.ix_(rows,cols)]-=.175*mark
            sand[np.ix_(rows,cols)]-=.23*mark
    # The map survey stores just the nearest road. Project each spline
    # independently here so a crossing can't erase its side streets.
    rut=np.zeros_like(height)
    spoil=np.zeros_like(height)
    pressure=ease(.89+.41*weather+.15*grit-.23*wind)
    roads=[(w,path(nodes)-MARKET) for w,nodes in ROADS]
    roads=[(w,p) for w,p in roads if (abs(p).max(axis=1)<metres/2+6).any()]
    def turn(curve,road):
        # A quadratic arc joins the last four metres of a side street to
        # the nearer direction of travel on the through road.
        end=curve[-1]
        if abs(end).max()>metres/2+5: return curve
        for _,other in roads:
            if other is road: continue
            gap,j=cKDTree(other).query(end)
            if gap>.6 or not 20<=j<len(other)-20: continue
            sign=1 if (end-curve[-21])@(other[j+1]-other[j-1])>=0 else -1
            t=np.linspace(0,1,34)[:,None]
            arc=curve[-21]*(1-t)**2+2*t*(1-t)*other[j]+other[j+20*sign]*t*t
            return np.vstack((curve[:-21],arc))
        return curve
    for width,road in roads:
        curve=turn(turn(road[::-1],road)[::-1],road)
        band=Image.new("L",(n,n))
        ImageDraw.Draw(band).line(list(map(tuple,curve*(n/metres,-n/metres)+n/2)),1,
                                  ceil(width*n/metres),joint="curve")
        rows,cols=idx=np.nonzero(band)
        points=np.column_stack((axis[cols],-axis[rows]))
        _,j=cKDTree(curve).query(points)
        tangent=np.gradient(curve,axis=0)
        tangent/=np.linalg.norm(tangent,axis=1)[:,None]
        tx,tz=tangent[j].T
        dx,dz=(points-curve[j]).T
        lengths=np.r_[0,np.cumsum(np.linalg.norm(np.diff(curve,axis=0),axis=1))]
        along=lengths[j]+dx*tx+dz*tz
        side=dz*tx-dx*tz+.036*wear[idx]+.088*np.sin(along*.53)
        loose=.52*wind[idx]+.56*drift[idx]+.43*np.sin(.39*along+width)
        ends=ease(np.minimum(along,lengths[-1]-along)/4.3)
        # No two drivers hold the same line. Each pass wanders over its own share of the road,
        # so tracks part, cross and fade under the ones that came later.
        room=max(.12,width/2-1.3)
        for age in (1,.74,.5)[:3 if width>4 else 2]:
            a,b,c=rng.uniform(0,2*np.pi,3)
            gauge=min(rng.uniform(.86,1.06),width*.25)
            line=room*np.clip(.72*np.sin(.083*along+a)+.42*np.sin(.21*along+b),-1,1)
            d=abs(abs(side-line)-gauge)
            tread=ease((.29-abs((along*4.4+1.9*d+.065*wear[idx]+a)%1-.5))*9)
            breadth=.185+.04*age-.055*loose
            life=ease(.62+.8*np.sin(.061*along+c)+.45*np.sin(.147*along+b)+.35*weather[idx])
            force=age*pressure[idx]*ends*life*(1-.94*ease(1.63*loose-.48))
            rut[idx]=np.maximum(rut[idx],force*ease((breadth-d)*7)*(.6+.4*tread))
            spoil[idx]=np.maximum(spoil[idx],force*ease((.146-abs(d-breadth-.041))*9))
    # Carts swing wide between the two through roads, each on a curve of its own.
    for cx,cz,rx,rz,turned,middle,sweep,age in ((-9,8,8.4,7.1,.3,-.85,.75,.6),(-7.4,9.6,9.9,7.7,-.2,-.6,.52,.4),
                                                (10.5,-7.2,7.3,9.1,.5,2.3,.66,.5),(8.8,-10,10.4,8.2,.1,2.75,.42,.33)):
        a,b=x-cx,z-cz
        u,v=a*cos(turned)+b*sin(turned),b*cos(turned)-a*sin(turned)
        radius=np.hypot(u/rx,v/rz)*(rx+rz)/2
        off=abs((np.arctan2(b,a)-middle+np.pi)%(2*np.pi)-np.pi)
        d=abs(abs(radius-(rx+rz)/2+.2*wind)-.96)
        rut=np.maximum(rut,age*pressure*ease((sweep-off)*3)*ease(.6+.9*wind)*ease((.21-d)*7))
    del a,b,u,v,radius,off
    # Everyone on foot cuts over the crossing. Their steps break up the ruts and dull the sand.
    trodden=ease((13.5+5*wind+3*weather-np.hypot(x*.8,z))/7)*ease(.62+.75*grain(29)+.4*weather)
    rut*=1-.8*trodden
    spoil*=1-.7*trodden
    heels=trodden*ease((grain(152)+.35*grit-.42)*3.2)
    bed-=.1*heels
    sand-=.115*heels+.04*trodden
    del pressure,d,wind,trodden,heels
    pebble*=ease(.58+.67*spoil-.86*rut+.32*weather)
    bed+=.24*pebble+.16*spoil-.33*rut
    sand+=.16*pebble+.104*spoil-.39*rut-.18*joint*laid*(1-margin)
    contact=ease(1-distance*3)
    # R weathered value, G height over the bedding, B road sand, A how much of the square lies here, and over a half exposed slab.
    value=sand+(stone-sand)*paving-.23*contact
    surface=bed+(height-bed)*paving
    road=ease(.69+lane+.56*weather+.24*drift+.15*grit)
    # Sand carried out of the market thins over the salt, in tongues and at last in crumbs. Along a street the wheels take it further.
    outward=(x**4+z**4)**.25-50-6*grain(7)-2.6*grain(24)-.5*weather
    square=ease(.5-outward/(5+9*ease(1.4+lane))+.42*grit+.24*weather)*ease((metres/2-np.maximum(abs(x),abs(z)))/3)
    layers=np.stack((value,surface,road,.5*square+.5*paving*ease(4*square-3)),axis=-1)
    assert np.isfinite(layers).all() and surface[joint>.95].mean()<surface[joint<.05].mean()
    assert surface[rut>.8].mean()<surface[spoil>.8].mean() and np.any(layers[:,:,3]>.95)
    side=abs(street(1,x,z)*16-8)
    approach=(lane>.1)&(lane+side<2)
    assert rut[approach].mean()>.09, "Missing tread on the narrow market streets"
    save(image(np.rint(layers*255)),OUT/"RedSaltMarket.png")
    return layers


def market_picture(atlas,layers):
    """Lay the square into the map's own picture in the colours AmberGround.shader gives it up close.
    The wide view, loose earth, craters and the chart all take the ground's colour from that picture."""
    source=(OUT/"AmberGround.shader").read_text().split("half4 grit=")[1].split("if (market>=1)")[0]
    dry,wheeled,slab=(np.array([float(v) for v in c.split(",")],dtype="f")
                      for c in re.findall(r"half3\(([.\d]+,[.\d]+,[.\d]+)\)",source))
    value,_,road,lies=(layers[:,:,i,None] for i in range(4))
    square,paving=saturate(2*lies),saturate(2*lies-1)
    bed=dry+(wheeled-dry)*road
    bed+=(slab-bed)*paving
    grain=square*np.maximum(.18,1+1.27*(value-.5))
    # 120 m of the square lie on this many of the picture's pixels, counted out from the middle.
    n,wide=len(atlas),2*int(60*len(atlas)/SPAN)
    edge=len(layers)*(1-wide*SPAN/n/120)/2
    def small(a):
        return np.stack([np.asarray(Image.fromarray(a[:,:,i]).resize((wide,wide),Image.Resampling.BOX,
            (edge,edge,len(layers)-edge,len(layers)-edge))) for i in range(a.shape[2])],axis=-1)
    window=atlas[(n-wide)//2:(n+wide)//2,(n-wide)//2:(n+wide)//2]
    before=linear(saturate(window/255))
    window[:]=255*encoded(before*(1-small(square)+.23*small(grain))+.77*small(bed*grain))


def street_surface():
    field=ground.street_map(ROADS)
    save(image(np.rint(field*255)),OUT/"RedSaltStreets.png")
    return field


def floors(tint,x,z,lane,grain,wash):
    """The market's side street and the yard behind it: beaten lime floors inside a course of kerb stones."""
    for a,b,w,h in [(543,527,11,21),(571.5,526,7.5,11.5)]:
        area=np.ix_(abs(z[:,0]-b)<h+3,abs(x[0]-a)<w+3)
        u,v=x[0,area[1]]-a,z[area[0],0]-b
        rough,dust=grain[area],wash[area]
        dx,dz=abs(u)-w,abs(v)-h
        edge=np.maximum(dx,dz)+.12*rough+.1*np.sin(.7*u+.9*v)
        colour=rgb("cbb695")*(1+.075*dust+.06*rough)[:,:,None]
        # Feet sweep the middle clean. Fines and straw gather along the walls.
        colour+=(rgb("a48b69")-colour)*(.5*ease(1+edge*.45+.5*dust))[:,:,None]
        run=np.where(dx>dz,v,u)
        block=np.floor(run/1.4)
        lost=np.sin(block*12.99+7*(dx>dz))>.72
        kerb=ease((edge+.8)*5)*ease(-edge*5)*~lost
        colour+=(rgb("e4d8be")*(1+.09*np.sin(block*5.7))[:,:,None]-colour)*kerb[:,:,None]
        cover=(1-.85*lane[area])
        tint[area]*=1-(.44*ease(1-abs(edge-.4)*2.2)*cover)[:,:,None]
        tint[area]+=(colour-tint[area])*(ease(.5-edge*4)*cover)[:,:,None]


def pixels(line,scale,west=0,north=H):
    return [((x-west)*scale,(north-z)*scale) for x,z in line]


def soil(alt,slope,basin,drift,grain,chips,wash,patch,dune=0):
    """Colour, bare rock and light of the open desert, from its landform. A dune is sand to the top, however steep."""
    sand=saturate(.43+drift*.45+.28*patch(16)+.14*wash-.21*basin)
    tint=rgb("9c8263")+(rgb("cfb68f")-rgb("9c8263"))*sand[:,:,None]
    stratum=np.sin(alt*3.48+chips*.81+wash*1.3+grain*.4)
    firm=1-saturate(1.6*dune)
    rock=ease(2*((slope*firm-.26)*3.6+.35*wash+.41*chips+.25*grain+.43*firm*saturate((alt-8)/5))-.5)
    oxide=saturate(.44+.39*patch(25)+.13*wash+.19*stratum-.24*basin)
    ledge=rgb("7d6552")+(rgb("b3937a")-rgb("7d6552"))*oxide[:,:,None]
    tint+=(ledge-tint)*(.42*rock)[:,:,None]
    return tint,rock,1+grain*.086+chips*.045+wash*.038-.075*basin+rock*(.12*stratum+.094*grain)


def country(alt,slope,basin,past,lane,rail,patch):
    wash=patch(64)+.46*patch(218)
    tint,rock,light=soil(alt,slope,basin,1,patch(912),patch(369),wash,patch)
    tint+=(HARDPAN-tint)*(.88*saturate(.5+lane/2.75))[:,:,None]
    return tint*(light+.061*patch(22)*(1-rock))[:,:,None]


def shortcuts(footpaths,lots,walls):
    """Cut straight across each gap. Turn only where a wall or a lot gets in the way."""
    runs=ground.wall_runs(walls)
    plots=[p for p in lots if (p["x"],p["z"]) not in walls]
    centers=np.array([(p["x"],p["z"]) for p in plots])
    radii=np.array([p["radius"]+.62 for p in plots])
    pads=[p for p in plots if "half" in p]
    def clear(line,stop=None):
        a,step=line[0],line[-1]-line[0]
        t=np.clip((centers-a)@step/(step@step),0,1)
        hit=np.linalg.norm(centers-a-t[:,None]*step,axis=1)<radii
        if stop is not None: hit[stop]=False
        return not hit.any() and runs.query(line)[0].min()>1.1 and all(pad_gap(p,line).min()>.62 for p in pads)
    walks=[]
    for trail in footpaths:
        points=np.vstack((trail[:-1:10],trail[-1]))
        pieces=[]
        i=0
        while i<len(points)-1:
            a=points[i]
            for j in range(len(points)-1,i,-1):
                length=np.linalg.norm(points[j]-a)
                line=np.linspace(a,points[j],max(2,ceil(length*5)))
                if j==i+1 or clear(line): break
            pieces.append(line)
            i=j
        walks.append(np.concatenate(pieces))
    yield from walks
    # Branch off to fetch water or carry goods to the stalls.
    network=cKDTree(np.concatenate(walks))
    for i,p in enumerate(plots):
        if p.get("variety",p["model"]) not in ("Stores","Cistern","SaltBench","RugStall","SpiceStall","KilnStack"): continue
        gap,j=network.query(centers[i])
        if radii[i]<gap<10:
            start=network.data[j]
            spur=np.linspace(start,centers[i]+(start-centers[i])*p["radius"]/gap,48)
            if clear(spur,i): yield spur


def door_paths(houses,ruins,routes,walls):
    """Reach the street directly or join a walk already connected to it."""
    roads=np.concatenate(routes)
    plots=houses+ruins
    sites=cKDTree([center for center,*_ in plots])
    runs=ground.wall_runs(walls)
    def clear(i,route):
        if route is None or runs.query(route)[0].min()<1.12: return False
        for j in sites.query_ball_point(route[0],np.linalg.norm(route[-1]-route[0])+11):
            if i==j: continue
            center,side,front,w,d=plots[j]
            delta=route-center
            if np.any((abs(delta@side)<w+.89)&(abs(delta@front)<d+.89)): return False
        return True
    doors=[(center+d*front,front) for center,_,front,_,d in houses]
    paths={}
    for i,(door,front) in enumerate(doors):
        route=ground.driveway(door,front,roads,on_foot=True)
        if clear(i,route): paths[i]=route
    for i,(door,front) in enumerate(doors):
        if i in paths: continue
        candidates=np.concatenate([roads[::5],*[line[::2] for line in paths.values()]])
        for j in np.linalg.norm(candidates-door,axis=1).argsort():
            route=ground.driveway(door,front,candidates[j:j+1],on_foot=True)
            if clear(i,route):
                paths[i]=route
                break
        assert i in paths, ("Disconnected door",door)
    return [paths[i] for i in range(len(houses))]


def courts(n,houses,walls,paths,footpaths,lane):
    """Traffic scours a pale path. Stains collect against the shaded wall, blown sand against the lee one."""
    yard,wet,walk,blown=[Image.new("L",(n,n)) for _ in range(4)]
    pad,drip,feet,drift=map(ImageDraw.Draw,(yard,wet,walk,blown))
    unit=n/SPAN
    # Adjoining plots share a working surface, unless a street divides them.
    # Use the room between the two facades, not an apron around each house.
    plots=[center for center,*_ in houses]+[np.asarray(wall[1]) for wall in walls.values()]
    corners=[[center+u*w*side+v*d*front for u in (-1,1) for v in (-1,1)]
             for center,side,front,w,d in houses]+list(walls.values())
    for a,b in sorted(cKDTree(plots).query_pairs(19)):
        start,end=plots[a],plots[b]
        i,j=np.asarray(pixels(np.linspace(start,end,36),unit,-32,NORTH),dtype=int).T
        if lane[j,i].max()>.35: continue
        ends=np.asarray(corners[a]+corners[b])
        pad.polygon(pixels(ends[ConvexHull(ends).vertices],unit,-32,NORTH),255)
    for route in footpaths:
        line=pixels(route,unit,-32,NORTH)
        width=1.09 if np.linalg.norm(route[-1]-route[0])<10 else 1.63
        feet.line(line,239,round(unit*width),joint="curve")
    for (center,side,front,w,d),route in zip(houses,paths,strict=True):
        rng=ground.dice("yard",*map(int,center))
        # A tongue of sand runs round the back corner out of the wind and thins along the wall.
        wind=ground.dice("wind",*map(int,center))
        lee=side if side[0]-.4*side[1]>0 else -side
        reach,length=wind.uniform(.9,1.5),wind.uniform(.9,1.6)*d
        drift.polygon(pixels([center+u*lee-v*front for u,v in (
            (w-.2,d-length),(w+.25,d-length),(w+reach,d-.25*length),(w+.8*reach,d+.45),
            (w-.2,d+.7*reach),(.45*w,d+.2),(.45*w,d-.2))],unit,-32,NORTH),255)
        # The sun is in the northwest. Runoff lasts along the opposite flank.
        if side[0]-.49*side[1]<0: side=-side
        def draw(points):
            return pixels([center+u*side+v*front for u,v in points],unit,-32,NORTH)
        # At 33 cm per texel a single line straddles the outside edge of the footing.
        a,b=w+.13,d+.13
        drip.line(draw([(-a,b),(a,b),(a,-b),(-a,-b),(-a,b)]),215,1)
        line=pixels(route,unit,-32,NORTH)
        width=rng.uniform(1.34,2.05)
        feet.line(line,255,round(unit*width))
        i,j=np.asarray(line,dtype=int).T
        on=np.flatnonzero(lane[j,i]>.28)
        q=route[on[0]] if len(on) else route[-1]
        # The yard reaches from the door jambs to the lane. Feet spread at either end.
        step=route[-1]-route[0]
        step/=np.linalg.norm(step)
        across=step[::-1]*(-1,1)
        if side@across<0: across=-across
        pad.polygon(pixels([route[0]-side*w,route[0]+side*w,q-2*across,q+2*across],unit,-32,NORTH),255)
        for a,direction,span in ((route[0],step,1.27),(q,-step,1.85)):
            b=a+direction*min(1.86,.32*np.linalg.norm(q-route[0]))
            feet.polygon(pixels([a-span*across,a+span*across,
                                 b+width*.5*across,b-width*.5*across],unit,-32,NORTH),171)
    for wall in walls.values():
        drip.line(pixels(wall,unit,-32,NORTH),185,round(unit*.66),joint="curve")
    return yard,wet,walk,blown


def surface(lots,props,h,salt,dune,pan,rng,walls,footpaths,houses,routes,paths,market):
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
    tint,rock,exposure=soil(alt,slope,basin,drift,grain,chips,wash,patch,drift)
    # The wheel paths, yards, and tracks to doorways come from the same
    # splines and wall bearings as the packed lanes and garrison survey.
    lanes,ruts=ground.roadmask(n,ROADS,verge=True)
    frontages=[p for p in lots if (p["x"],p["z"]) not in walls and p.get("variety") not in ground.STREET_PROPS]
    yards,access=ground.farmyards(frontages,n,BASES[0],routes)
    pad=ImageDraw.Draw(yards)
    wear=ImageDraw.Draw(access)
    for route in footpaths:
        line=pixels(route,unit,-32,NORTH)
        pad.line(line,145,round(unit*1.8),joint="curve")
        wear.line(line,148,round(unit*.95),joint="curve")
    for wall in walls.values():
        pad.line(pixels(wall,unit,-32,NORTH),215,round(unit*2.2),joint="curve")
    # Feet and hooves break the ground up around each house, further on one side
    # than the other, so neighbouring yards run together.
    trod=mask(yards,2.4)
    evaporite=np.random.default_rng(1907)
    inside=project(shore(pan,h,evaporite),n)+3.5*chips+2*grain
    beds=project(salt,n)
    salt=crust(np.minimum(inside,29-43*trod+9*wash+5*chips+2*grain),evaporite,unit)
    # Brine wicks up past the last crust and keeps the mud around it dark.
    damp=ease((inside+17)/13)*(1-ease((inside-4)/22))*saturate(.75+.35*wash+.3*chips)
    tint+=(rgb("8b7053")-tint)*(.62*damp*(1-rock))[:,:,None]
    tint+=(rgb("e0d8c6")-tint)*salt[:,:,None]
    salt_beds(tint,x,z,beds,grain,wash)
    # Flash floods leave pale sand in the gullies and a darker damp bank beside it.
    bed=project(ground.streams(h),n)
    gully=saturate(bed*1.5+.22*chips+.14*grain-.34)*(1-rock)
    tint+=(rgb("d6c4a3")-tint)*(.8*gully)[:,:,None]
    exposure-=.15*saturate(bed*3)*(1-saturate(bed*1.8))
    exposure+=drift*.061*patch(22)*(1-rock)
    del alt,drift,slope,basin

    contact=Image.new("L",(n,n))
    stamp=ImageDraw.Draw(contact)
    occupied={tuple(center) for center,*_ in houses}
    for p in props:
        if p["model"]=="Tuft" or (p["x"],p["z"]) in occupied: continue
        if wall:=walls.get((p["x"],p["z"])):
            line=pixels(wall,unit,-32,NORTH)
            stamp.line(line,255,round(unit*1.2),joint="curve")
            continue
        a,b=(p["x"]+32)*unit,(NORTH-p["z"])*unit
        r=unit*max(p["radius"],p["size"]*(1.76 if p["model"].startswith(TREES) else .91))
        stamp.ellipse((a-r,b-r,a+r,b+r),255)
    lane=saturate(mask(lanes,.31)*(1.18+.13*grain))
    rut=np.maximum(mask(ruts,.16),mask(access,.18))*saturate(.79+.36*chips+.25*grain)
    verge=saturate(mask(lanes,1.33)-lane)
    trod+=.24*wash+.22*chips+.11*grain
    apron=ease((trod-.55)*2)*saturate(.58+.5*chips+.22*wash+.2*grain)
    crumbs=ease(1-abs(trod-.36)*3.6)*ease((grain+.6*chips-.5)*4)
    earth=saturate(np.maximum(lane,apron)+rut*.44)
    # Traffic presses the sand into a pale, hard strip and throws the stones to
    # its edges. On the salt the same wheels drag brown mud over the white.
    strip=HARDPAN+(rgb("b39c7a")-HARDPAN)*np.maximum(salt,.8*apron*(1-lane))[:,:,None]
    # Blown sand lies over it in places.
    tint+=(strip-tint)*(earth*saturate(.78+.3*wash+.16*chips))[:,:,None]
    stones=verge*saturate(.35+1.1*chips+.6*grain+.4*wash)
    stones=np.maximum(stones,crumbs*(1-lane))
    tint+=(rgb("907a62")-tint)*(stones*.7)[:,:,None]
    # Merge nearby courts before breaking the salt edge. Only the edge moves:
    # the same sand grain and wheel marks continue through the change of soil.
    yard,wet,walk,blown=courts(n,houses,walls,paths,footpaths,lane)
    edge=mask(yard,1.5)
    edge+=edge*(1-edge)*(.85*grain+1.1*chips+.48*wash)
    worn=ease((edge-.16)*1.65)*(1-lane)
    # The same sand is polished underfoot. A broken fringe of kicked stones
    # separates the worn middle from the compacted soil on either side.
    tread=mask(walk,.21)
    light=saturate((tread-.16+.24*grain+.08*chips)*1.45)*(1-lane)
    fringe=ease(1-abs(tread-.38)*3.1)*ease((grain+.45*chips-.17)*3)
    tint*=1+light[:,:,None]*np.array([.194,.166,.125],dtype="f")
    exposure*=1-worn*(1-light)*(.119+.026*chips+.018*wash)-.082*fringe
    exposure*=1-.43*mask(wet,.08)*saturate(.91+.24*grain)*(1-light)*(1-lane)
    # Blown sand covers the stain and the stones, and runs out in the grain of the soil under it.
    sand=ease((mask(blown,.36)+.16*grain+.13*chips-.2)*1.7)*(1-lane)*(1-light)
    tint+=(rgb("d3bd98")-tint)*(.72*sand)[:,:,None]
    exposure+=(1+.07*grain-exposure)*(.8*sand)
    earth=np.maximum(earth,.84*worn)*(1-.78*light)
    floors(tint,x,z,lane,grain,wash)
    exposure*=1-.3*rut*(1-light)+.052*lane*wash+.047*apron
    gravel=saturate(rock*.94+salt*.27+grain*.18)*(1-earth)
    gravel+=earth*saturate(.44+.3*chips+.18*wash-.25*rut)+.8*verge
    gravel=(gravel*(1-.43*worn)*(1-.8*light)+.4*fringe)*(1-.9*sand)
    # The lens darkens real contacts. Leave only the faint grime of the overview.
    exposure*=1-.12*mask(contact,.9)
    atlas=tint*exposure[:,:,None]
    market_picture(atlas,market)
    atlas=image(atlas)
    plan=atlas.resize((SPAN,SPAN),Image.Resampling.BOX).crop((32,NORTH-H,32+W,NORTH))
    atlas.putalpha(image(255*earth))
    ground.camp_wear(atlas,BASES+FLANKS,False)
    atlas.save(OUT/"RedSaltGround.png")
    # Gravel is the only varying cover weight on Red Salt.
    image(saturate(gravel)*255).resize((2048,2048),Image.Resampling.BOX).save(OUT/"RedSaltCover.png")
    ground.far_cover(props,"RedSaltCanopy.png",folder=OUT)
    return plan


def chart(plan,h,lots,props,walls):
    dz,dx=np.gradient(h)
    # Sun in the northwest. Ink a hairline at each three metres of ascent.
    shade=np.clip((dz-dx)*62,-63,43)+.75*h-22*(h%3<.16)-8
    paper=image(np.asarray(plan,dtype="f")+shade[-2::-1,:W,None])
    chart=paper.resize((W*3,H*3),Image.Resampling.BICUBIC)
    d=ImageDraw.Draw(chart)
    for p in props:
        if p["model"]=="Stone" or p["model"].startswith(TREES+SHRUBS):
            a,b=3*p["x"],3*(H-p["z"])
            r=p["size"]*(8 if p["model"].startswith(TREES) else 4)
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
    lots,props,opposites=streets(plans)
    walls=ground.wall_lines(lots,OUT)
    footpaths=[path(nodes)+town+.5 for town,nodes in FOOTPATHS]
    survey(lots+CARS,walk,walls,footpaths)
    rng=np.random.default_rng(8802)
    terrain,salt,dune,ridge,pan=relief(rng)
    h,verge=grade(terrain)
    half=ground.half_sizes(plans.values())
    houses=list(ground.frontages(props,half))
    ruins=list(ground.frontages(props,half,fallen=True))
    walks=list(shortcuts(footpaths,lots,walls))
    routes=[path(route) for _,route in ROADS]+walks
    paths=door_paths(houses,ruins,routes,walls)
    h=ground.terraces(h,ground.distance(ROADS),props,half,SITES)
    for a,b in FLANKS:
        d=np.hypot(X-a,Z-b)
        h+=np.round((h[b,a]-h)*ease((2*APRON-d)/APRON),2)
    # The cars drove in later: they need room, but nobody levelled the ground for them.
    props.extend(CARS+scatter(lots+CARS,h,verge,salt,walk,rng))
    # Windbreaks follow the watered terraces. Keep the exposed salt open.
    shade=scatter_mask(lots,verge)&(walk>LANE)&(salt<.32)&(np.hypot(*np.gradient(h))<.2)
    for p in props[len(lots)+len(CARS):]:
        if p["model"]=="Tuft": continue
        a,b=p["x"],p["z"]
        shade[b-3:b+4,a-3:a+4]=False
    trails=cKDTree(np.concatenate(footpaths))
    for x,z,w,l,angle in [(486,309,6,3,-8),(502,694,11,4,0),(576,604,9,4,-18),
                          (613,680,12,4,-12),(639,611,9,4,-11),(704,638,10,5,28),(853,433,10,4,-22),
                          (124,441,6,5,42),(150,414,5,3,42),(523,615,6,5,-36),(1010,448,7,5,0)]:
        c,s=cos(radians(angle)),sin(radians(angle))
        for i in range(w):
            for j in range(l):
                grove=ground.dice("windbreak",x,z,i,j)
                u,v=5*(i-w/2)+grove.uniform(-.7,.7),5*(j-l/2)+grove.uniform(-.7,.7)
                a,b=round(x+c*u-s*v),round(z+s*u+c*v)
                if not shade[b,a] or blocks_alley(a,b,3) or trails.query((a,b))[0]<2.5: continue
                model=ground.shape(grove,grove.choice(("Poplar","Poplar","Maple","Hawthorn")))
                props.append(dict(x=a,z=b,model=model,size=round(grove.uniform(.52,.84),2),
                                  yaw=grove.randrange(360),radius=0))
                shade[b-3:b+4,a-3:a+4]=False
    roads=ground.road_cells(ROADS)
    props.extend(ground.yard_clutter(houses,walls,props,half,h,verge,footpaths+walks+paths,
                                     BASES+FLANKS,APRON,opposites=opposites,roads=roads))
    ground.export("RedSalt",BASES+FLANKS,TOWNS,props,SITES,h,OUT,roads=roads,soft=ridge[:-1,:-1]>.35)
    market=market_surface(props[:len(lots)],plans,street_surface())
    plan=surface(lots,props,h,salt,dune,pan,rng,walls,walks,houses,routes,paths,market)
    chart(plan,h,lots,props,walls)
    ground.beyond("RedSalt",h,lambda x,z,past: relief(np.random.default_rng(8802),x,z)[0],country,ROADS,[],BASES+FLANKS,OUT)


if __name__=="__main__":
    bake()
