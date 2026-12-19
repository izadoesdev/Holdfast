export const pitch = "Take streets, dig trenches and keep squads supplied in solo RTS battles or LAN with up to four players."

export const redSalt = {
  id: "red-salt", name: "Red Salt", season: "High Desert",
  description: "The road from West Wells to East Gate crosses Salt Market at the centre of Red Salt. Take the northern road through Quarry or the southern road through Kilns to go around the market.",
  landscape: "Red Salt with Salt Market at the centre, your base to the southwest and the rival base to the northeast.",
  width: 1280, height: 1024,
  // Metres from the southwest corner, as in Town.District.
  towns: [
    ["West Wells", 284, 266], ["Quarry", 395, 794], ["Salt Market", 640, 512],
    ["Kilns", 885, 230], ["East Gate", 996, 758],
  ] as const,
}

export const mapImage = `/media/${redSalt.id}.webp`
export const opening = { start: 100, delivery: 120, squad: 180, bunkhouse: 120, slots: 4 }

export type Chapter = {
  id: string
  title: string
  intro: string
  scene: string
  notes: [string, string][]
}

export const guide: Chapter = {
  id: "guide", title: "How to play",
  scene: "Two squads, a supply truck and an excavator at the starting base with four of 12 slots used.",
  intro: "In Town Control, two infantry squads, a loaded supply truck and an excavator use four of your 12 slots. Send both squads to West Wells to take two different streets.",
  notes: [
    ["Start a battle", "Choose Learn to play for training, or Change battle and <kbd>Enter</kbd> to deploy. After a battle, <kbd>Enter</kbd> starts a rematch. New battle returns to setup."],
    ["Your first order", "Pan with <kbd>WASD</kbd> and scroll to zoom. Select your squads, then right-click a town beside the score. Left-click to look there."],
    ["Recruit a squad", "Click People and press <kbd>1</kbd> on the Infantry tab. The first delivery brings six people. Free Towns calls its infantry Volunteers."],
    ["Draw a trench", "Press <kbd>T</kbd> and drag near your base. Release on green. Your squad keeps moving while the trench takes shape. <a href='/systems/construction/'>Build and repair</a> directly on the field."],
    ["Check your orders", "Press <kbd>L</kbd> for Radio or <kbd>M</kbd> for the map. A gold order is waiting for a reply."],
    ["Take a town", "Hold one block inside friendly lines. Elsewhere, hold two and lead. Capture a block with two fit soldiers on foot from one combat squad. Houses and trenches count. Support crews can defend or contest a block."],
    ["Pause and recover", "Press <kbd>Space</kbd> to pause for orders and again to let time pass. <kbd>Esc</kbd> cancels a tool. Open Training in the Field guide with <kbd>F1</kbd> to resume or retry skipped steps. Settings → Controls also links to the shortcuts."],
  ],
}

export const modes: Chapter = {
  id: "game-modes", title: "Game modes",
  scene: "Red Salt setup showing the four modes and the orders for taking separate town blocks.",
  intro: "Choose between four victory conditions before you deploy.",
  notes: [
    ["Town Control", "Each town has four blocks. One block earns one point per second if friendly ground surrounds the town. Otherwise, hold two and lead. Reach the goal with a lead to win. The default is 4,500."],
    ["Conquest", "Take the enemy headquarters. If yours falls, another base gives you 90 seconds to retake it. The last army in command wins."],
    ["Holdout", "Stop a regular supply truck and a fit guard on foot in West Wells. Clear the truck’s route, passengers and boarding orders. After the pickup report, stop within 20 m of FOB Alder. Bring home two groups out of three. Thorn can intercept them."],
    ["Breakthrough", "Hold a block in Quarry, Salt Market or Kilns. Get two squads into East Gate’s eastern streets while the route is open. Each needs two fit soldiers on foot there at the same time. Thorn can cut the route or stop the crossing."],
  ],
}

export const systems = [
  {
    id: "orders", title: "Orders and reports",
    scene: "A six-person squad in a trench with its order controls open.",
    intro: "A squad keeps moving until it hears your order to halt.",
    notes: [
      ["Selecting units", "Click one unit in a mixed selection to pick it alone. <kbd>Tab</kbd> selects mobile units without posted or reserved duties. Click a portrait to inspect, press <kbd>I</kbd> to follow or <kbd>F</kbd> to return."],
      ["Control groups", "Save a selection with <kbd>Ctrl</kbd> or <kbd>Cmd</kbd> and a number from 1 to 9. Hold <kbd>Shift</kbd> too to add units. Save an empty selection to clear it. Press the number to recall the group or double-tap to frame it. Numbered order cards take priority."],
      ["Squad orders", "Choose Suppress or a stance on the squad card. Auto lets soldiers choose their own stance. <kbd>X</kbd> holds position. Use <kbd>P</kbd> to mark a target. Moving keeps the mark. <kbd>Shift</kbd>+<kbd>P</kbd> clears it and allows free fire."],
      ["Hold fire", "Press <kbd>/</kbd> to hold or resume fire across the selection, including artillery. Shells already in flight will still land."],
      ["Mortar orders", "Choose Pick target and click the field or map. The crew aims at your mark even if the enemy moves. Without an observer the rounds spread farther apart. Find target stays available until the last shell lands or you issue another order."],
      ["Seen and heard", "Click a portrait to see when that person last saw something and when they heard about it. Another squad can confirm a report only if it recently saw the same person or vehicle."],
      ["What reaches your map", "A squad report can include older check-ins from individual people. A late sighting can’t overwrite a newer one."],
      ["Acknowledgment", "Group orders appear gold until acknowledged. Press <kbd>L</kbd> to open the radio log."],
      ["Command map", "Press <kbd>M</kbd> to view the latest reports. Old sightings stay where reported, become question marks and eventually disappear."],
      ["When the radio fails", "A runner can carry an outpost’s stock report back on foot."],
      ["After the battle", "Compare the reports each commander received in the radio logs."],
    ],
  },
  {
    id: "people", title: "People",
    intro: "A kind teammate may leave their route to help someone in another squad.",
    scene: "A selected Free Towns volunteer and the individual members of the squad.",
    notes: [
      ["Personality", "Every soldier has one of five personalities. Experience increases composure regardless of personality."],
      ["Independent decisions", "Each person has their own route, observations and physical condition. A medic can interrupt a journey for an urgent case."],
      ["Individual view", "Click a portrait to see what that person knows. Press <kbd>I</kbd> to follow them."],
      ["Fatigue", "Running tires people out. A tired recruit carrying a thermos can use it once while resting."],
      ["Regrouping", "Press <kbd>J</kbd> to locate the farthest member of a squad or <kbd>C</kbd> to regroup it."],
      ["Service records", "Each person keeps a service record of their last three reported milestones."],
    ],
  },
  {
    id: "logistics", title: "Logistics",
    intro: "Staff a bunkhouse first and your squad must wait for the second truck.",
    scene: "A loaded supply truck and a Free Towns flatbed at the delivery point.",
    notes: [
      ["At the top of the field", "Click Supplies to see the supply map or Delivery to find your main base. People opens Recruit. Slots opens Units when the roster is enabled. Inspect depot labels without changing deliveries. Right-clicks on the supply map issue no field orders."],
      ["Deliveries", `The first truck brings ${opening.delivery} supplies and six people. Later trucks bring up to three people to refill your reserve of 12. Each empty seat adds 10 supplies, up to 150 per delivery.`],
      ["Convoys", "Click Delivery to open headquarters and choose Upgrade convoy. Each extra truck takes 30 seconds to prepare. Once a truck sets out, orders and refunds affect the following load."],
      ["Field supply", "Each soldier can refill from a stocked FOB, depot or outpost within 35 m. Bring the squad leader or vehicle within 20 m for shared reserves or vehicle ammunition. Empty weapons get the first rounds."],
      ["Truck routes", "Choose Add supply truck at a forward base to buy a truck for repeat deliveries. Unassigned trucks choose a destination using reported shortages, cargo already on the way, priority and distance."],
      ["Missed deliveries", "A truck that returns undelivered restores its load to a surviving base and avoids that destination for a minute."],
    ],
  },
  {
    id: "outposts", title: "Outposts",
    scene: "An outpost showing 60 stores delivered by its runner and 180 still needed.",
    intro: "When the radio fails, a runner can bring the stock report back.",
    notes: [
      ["Delivery priority", "Select an outpost to see which base supplies it, change its delivery priority or pause deliveries."],
      ["Hire a runner", "Each outpost adds one unit slot. Hire a runner for 40 supplies and one person. Your squads stay on duty. The runner uses no slot and follows connected trenches to bring back up to 60 stores per trip."],
      ["Stock reports", "A staffed outpost reports every 30 seconds."],
      ["Supplying base", "Outposts draw supplies from the nearest base along their route back to the main base."],
    ],
  },
  {
    id: "construction", title: "Construction",
    scene: "A curved trench preview with the marked banks following the drawn path.",
    intro: "With nothing selected, the nearest idle excavator builds and digs. Select an excavator before placement to send it. Your squads keep their orders.",
    notes: [
      ["Buildings", "Press <kbd>Z</kbd> for Build. Pick a card, check the price and time, then click a green site. Leave the delivery road clear."],
      ["Facing and fit", "Drag to face a building. Use <kbd>Q</kbd> or <kbd>E</kbd> to turn, <kbd>R</kbd> for a quarter turn and <kbd>V</kbd> for free placement. Use <kbd>C</kbd> for the suggested site or turn on Fit nearby."],
      ["Draw a trench", "Press <kbd>T</kbd> and drag over clear ground. As drawn follows your hand. Straight joins the ends. Zigzag adds bends. Release on green."],
      ["Adjust the line", "You can also click both ends. In As drawn, <kbd>V</kbd> pins a bend and <kbd>Backspace</kbd> or Undo point removes one. Repeat or <kbd>Shift</kbd> chains clicked ends. For defences, <kbd>C</kbd> pins a corner. Right-click undoes a corner, and <kbd>Esc</kbd> exits."],
      ["Taking cover", "Choose Dig in on the squad card, then click the ground for a short trench or drag to draw one. To enter a finished trench, choose Occupy or right-click it with infantry selected. If it only fits part of the squad, the rest seek cover nearby."],
      ["Inspect a job", "Click a construction marker to see progress, time left on site and the refund for cancelling. Find the excavator or send help from the same panel. Outpost markers open the staffing plan."],
      ["Cancel work", "Use Cancel on the job panel, or leave placement, point at unfinished work and press <kbd>Delete</kbd> or <kbd>Backspace</kbd>."],
      ["Move on", "Place trenches, defences and forward bases in a base area or within 30 m of a unit. It can leave once you place the order. Keep control of buildings during repairs or conversions. After 30 seconds of interrupted work, unused supplies return automatically."],
      ["Infantry help", "Select any infantry squad and right-click an unfinished job. Each soldier at work adds 10% speed, up to 60%. Machine work stops if the excavator leaves. Rifle and guard squads inside a trench can choose Extend to dig by hand."],
      ["Upgrade a nest", "Click a friendly MG nest and hover over Upgrade to bunker to compare firing arcs. A roof and two extra posts cost 60 supplies and take 14 seconds before bonuses. The crew, facing and trench entrance stay in place. Hold <kbd>V</kbd> to place a separate bunker."],
      ["Depots and outposts", "A depot holds 480 stores and refills trucks. An outpost holds 240 stores and offers first aid and twelve trench positions."],
      ["Time and supplies", "Each excavator digs 2 m per second before help. Bends take longer. Trenches are free. Sandbags, wire and tank traps cost supplies by the metre."],
      ["Work near a base", "Union builds 35% faster within 20 m of a stocked, uncontested base, depot or outpost. Trenches take the same time for everyone."],
      ["Repair or adapt", "Click an existing building to repair and fortify it or fit a service. <a href='/systems/buildings/'>Compare building options</a>."],
      ["New forward bases", "Each opens a recruitment queue, adds four unit slots and establishes a supply road."],
    ],
  },
  {
    id: "buildings", title: "Buildings",
    scene: "The domed hall and cloth stalls along the road through Salt Market.",
    intro: "Convert a house into a medbay and save 55 supplies. A purpose-built clinic treats people faster.",
    notes: [
      ["Building services", "Click a building to fit a medbay, supply depot, radio station or bunkhouse. Each needs one person and half the usual supplies, rounded up. A collapse cancels work and redirects people on the way."],
      ["Structural damage", "As condition falls below 75%, 50% and 25%, positions nearest the original damage close and their occupants move out."],
      ["Repairs", "Click a building for Fortify or Repair and fortify, both 60 supplies. Deselect mortars and artillery before using <kbd>Alt</kbd>+right-click to fortify. A selected mortar or artillery vehicle turns the shortcut into a fire order. To occupy it with infantry, choose Send inside or right-click."],
    ],
  },
  {
    id: "recruitment", title: "Recruitment",
    scene: "The Free Towns support roster with supply trucks and the command bus.",
    intro: "Additional bases let you recruit multiple squads at the same time.",
    notes: [
      ["Reinforcements", `Recruit a squad for ${opening.squad} supplies and six people. Orders reserve supplies, people and a unit slot.`],
      ["At the unit limit", `A bunkhouse adds ${opening.slots} slots. Build one for ${opening.bunkhouse} supplies and two people or convert a house for ${opening.bunkhouse / 2} supplies and one person.`],
      ["Infantry", "Press <kbd>R</kbd> for Recruit. Cards 1–7 order infantry, medics, gunners, an AT team, mortars, marksmen and drones. Free Towns calls its infantry Volunteers, its medics Rescue crew, its gunners Town guard and its drone team Survey crew."],
      ["Vehicles", "Cards 1–5 order a tank, infantry support vehicle, light transport, excavator and mobile artillery. Frontier adds the Katyusha on 6. Union and Frontier use an MRAP and Free Towns uses a Dorna pickup. Each light transport carries six passengers and 120 stores."],
      ["Lost your last excavator?", "Choose Recruit → Vehicles → 4. Even at the unit limit, you can order one replacement for 150 supplies and one person. It counts towards your total. Build a bunkhouse to make room for the next order."],
      ["Support", "Press 1 for a supply truck or 2 for an ambulance. Free Towns can order a command bus on 3. Use <kbd>Y</kbd> for the Reaper."],
      ["Parallel queues", "Queue up to 12 orders per base. Each base processes one at a time, so different bases can recruit simultaneously."],
      ["Rally points", "Press <kbd>G</kbd> to set where newly recruited units gather."],
      ["Refunds", "Losing a base refunds unfinished orders. A blocked exit holds up everyone behind the first group."],
    ],
  },
  {
    id: "movement", title: "Movement and terrain",
    scene: "A truck and infantry crossing the market from different approaches.",
    intro: "People can vault low barriers that vehicles must find a way around.",
    notes: [
      ["On foot", "People can vault low barriers when moving through the district."],
      ["Transport", "Select infantry and right-click a parked friendly vehicle. Once everyone is aboard, drive to cover and press <kbd>Shift</kbd>+<kbd>U</kbd> to unload. Dismount infantry to take a block."],
      ["Turning space", "Give wheeled vehicles room to turn. Leave the delivery lane at your base clear."],
      ["Changing pace", "Hold <kbd>Shift</kbd> and right-click to run. Vehicles keep their normal pace."],
    ],
  },
  {
    id: "recovery", title: "Recovery",
    intro: "A replacement starts with a new name and no experience.",
    scene: "A medic carries a casualty past a smoking wreck beside a trench.",
    notes: [
      ["Keeping pace", "One volunteer may slow down for an injured teammate. Both choose their own routes and keep moving through bottlenecks."],
      ["Getting back on foot", "Medics can carry injured people to care on their own. Treatment can restore mobility before full fitness."],
      ["Permanent losses", "Death is permanent. A replacement comes from your available pool of people."],
      ["Replacements", "Once a death is confirmed by radio, gather the squad for six quiet seconds at a friendly base, bunkhouse or stocked outpost. A parked supply truck or infantry support vehicle with stores can also help."],
      ["Vehicle repairs", "Park out of combat at a friendly base, depot or stocked supply truck. Each point of hull damage takes four seconds to repair and costs company supplies."],
      ["Replacement costs", "The game rounds up one person’s share of the unit cost. You also need one person in reserve."],
    ],
  },
  {
    id: "sound", title: "Field sound",
    scene: "Audio controls for combat, radio chatter, orders and battle cues.",
    intro: "Clear the tree a bird is singing in and the birdsong stops.",
    notes: [
      ["Vehicles", "Engines follow vehicle speed and distance, while tracks and tires sound different."],
      ["Environmental sound", "Individual trees carry birdsong. Smaller sounds recede as you zoom out."],
      ["Radio traffic", "Slow links add hiss. A second squad can confirm a sighting only if its own recent observations match."],
    ],
  },
  {
    id: "commander", title: "Rival commander",
    scene: "The Red Salt command map showing the five towns and control of each objective.",
    intro: "Your rival knows a town is contested before anyone reports who is there.",
    notes: [
      ["Shared rules", "The rival commander pays the same prices and receives deliveries on the same schedule."],
      ["Town Control", "The commander spreads squads across streets, arranges relief and sends a third squad to break a tie."],
      ["Difficulty", "Easy, Regular and Veteran change how quickly the commander reacts and how often it reviews its plans."],
      ["Limited information", "Like you, the rival makes decisions from its own reports and public objectives. Compare each army’s last seven dispatches after a battle."],
      ["Past results", "In base modes, up to 24 outcomes shape the rival’s decisions near each objective. Failures carry more weight than successes and their influence fades over ten game minutes."],
    ],
  },
] as const satisfies readonly Chapter[]

export type SystemId = typeof systems[number]["id"]
export const groups: [string, SystemId[]][] = [
  ["Giving orders", ["orders", "commander"]],
  ["People in the field", ["people", "movement", "recovery", "sound"]],
  ["People and supplies", ["logistics", "outposts", "recruitment"]],
  ["Developing your base", ["construction", "buildings"]],
]

// Follow the effects of each system into two others, independent of directory order.
export const related: Record<SystemId, [SystemId, SystemId]> = {
  orders: ["people", "outposts"], commander: ["orders", "recruitment"],
  people: ["movement", "recovery"], movement: ["people", "sound"],
  recovery: ["buildings", "recruitment"], sound: ["movement", "orders"],
  logistics: ["recruitment", "outposts"], outposts: ["logistics", "orders"],
  recruitment: ["logistics", "buildings"], construction: ["buildings", "recruitment"],
  buildings: ["construction", "recovery"],
}

export type Example = [string, [string, string][], number?]
export const examples: Record<Exclude<SystemId,"sound">, Example> = {
  orders: ["Send a halt order", [
    ["Order sent", "The group keeps moving. Distance, fatigue, injury and radio traffic all affect when the order arrives."],
    ["Order received", "The group stops and sends confirmation. The order on your screen is still gold."],
    ["Confirmed", "The confirmation reaches you. Only now does the gold order clear."],
  ]],
  people: ["A teammate needs help", [
    ["Well rested", "A kind person may stop to help someone from another group without receiving an order."],
    ["After a long run", "The same person may now be too tired to help."],
    ["On the move", "Kind and Steady teammates are more likely to slow down for an injured walker. Fatigue and distance can change who volunteers."],
  ]],
  movement: ["Who moves first at a crossing?", [
    ["Vehicle first", "People wait for the back of the vehicle to clear before crossing behind it."],
    ["Person first", "The driver can slow down to let someone already crossing reach the other side."],
    ["Blocked road", "After ten seconds blocked, a driver can ask an idle vehicle to move aside."],
  ]],
  recovery: ["Replace a squad member", [
    ["Confirm the loss", "The radio report must confirm the death. A replacement can join even if the body is unreachable."],
    ["Gather the squad", "Keep the survivors together and out of combat for six seconds near a base, bunkhouse, stocked outpost or parked support vehicle with stores."],
    ["Pay for a replacement", `A six-person rifle squad costs ${opening.squad} supplies, so one replacement costs ${Math.ceil(opening.squad / 6)} supplies and one person.`],
  ]],
  commander: ["How often can your rival change plans?", [
    ["Easy", "Every 10 seconds. The commander still checks what it can buy every five seconds."],
    ["Regular", "Every 7.5 seconds. Purchases stay on the same five-second schedule."],
    ["Veteran", "Every five seconds. Your rival reviews plans twice as often as on Easy, with the same prices and deliveries."],
  ], 1],
  logistics: ["Trucks in the convoy", [[45, 0], [36, 240], [31, 270], [30, 300], [29, 330], [28, 360], [27, 390], [26, 420]].map(([seconds, price], i) => [
    String(i + 1), `Delivery every ${seconds} seconds. ` + (price ? `This truck costs ${price} supplies and three people. The faster schedule starts after the current load arrives.` : "Your first delivery arrives after 15 seconds."),
  ])],
  outposts: ["Request a stock report", [
    ["By radio", "The outpost sends its latest count. Trucks use that report to decide where supplies are needed."],
    ["Signal lost", "An available runner leaves on foot. The count reflects what was in stock when they set off."],
    ["Signal restored", "If a newer radio report arrives first, the base ignores the runner’s older count."],
  ]],
  recruitment: ["Place a recruitment order", [
    ["Queue a squad", "Your base reserves the people, supplies and unit slot. It checks for space for every arriving person."],
    ["Exit blocked", "The whole queue waits. If the first group still can’t leave after 30 seconds, that order is refunded."],
    ["Cancel an order", "Cancel before dispatch to recover the supplies, people and unit slot."],
  ]],
  construction: ["Start a building project", [
    ["Plan a site", `Place a bunkhouse in a friendly base area. You need ${opening.bunkhouse} supplies and two people to staff it.`],
    ["Enemy nearby", "A recent enemy report can block placement. Move the plan back towards your base or secure the ground and try again."],
    ["Place the order", `Click when the outline turns green. The excavator builds the bunkhouse and adds ${opening.slots} unit slots when finished.`],
  ]],
  buildings: ["Choose a medical facility", [
    ["Convert a house", "A medbay costs 55 supplies, needs one person and takes 55% of the normal construction work."],
    ["Build a clinic", "A clinic costs 110 supplies and two people. It treats patients 25% faster than a converted medbay."],
    ["Damaged house", "Choose the service you want. The crew can repair and convert a damaged building in the same job."],
  ]],
}
