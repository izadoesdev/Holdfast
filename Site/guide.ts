export const pitch = "Capture and hold towns in a single‑player RTS. Every soldier has a personality, and in modes like Conquest, the rival AI remembers its mistakes."

export const districts = [
  {
    id: "alder", name: "Alder Reach", season: "Low Water",
    description: "Farms and orchards surround a mill, with six crossings connecting both sides of the river.",
    landscape: "Two engineers look out over the Alder River at dawn.",
  },
  {
    id: "frostmill", name: "Frostmill", season: "First Snow",
    description: "Four road bridges cross the reservoir narrows near the snowy harbor and freight yards. The viaduct carries only rail traffic.",
    landscape: "A crane towers over the snowy harbor near the rail viaduct.",
  },
  {
    id: "hollow", name: "Dry Hollow", season: "Dry Season",
    description: "A saddle connects grassy ridges, and only four buildings across the district can be entered.",
    landscape: "A supply convoy follows a dirt road through the sunlit hills.",
  },
  {
    id: "basin", name: "White Basin", season: "Deep Snow",
    description: "Snowy shelves surround a bowl with two passes and a road around the outside.",
    landscape: "Two engineers cross the moonlit snow above the outer road.",
  },
]

export type Chapter = {
  id: string
  title: string
  intro: string
  scene: string
  notes: [string, string][]
}

export const guide: Chapter = {
  id: "guide", title: "How to play",
  intro: "You command Blue in Alder Reach, where five towns earn points for whoever holds them. The first company to reach 4,500 points wins.",
  scene: "The starting company at FOB Alder with the build menu open.",
  notes: [
    ["Your starting company", "Begin with four engineers and an excavator. Town Control also gives you scouts at deployment."],
    ["Command map", "Press <kbd>M</kbd> to see the latest position reports. Your orders take time to reach people."],
    ["Giving orders", "Select a unit and right-click to move it. Press <kbd>Space</kbd> to pause while issuing orders."],
    ["How to win", "Each uncontested town earns one point per second. Hold three for 25 minutes to reach the default target."],
  ],
}

export const modes: Chapter = {
  id: "game-modes", title: "Game modes",
  intro: "Choose between four victory conditions before you deploy.",
  scene: "The five flags in Alder Reach, from Ferry to East Mill, on the command map.",
  notes: [
    ["Town Control", "Each uncontested town earns one point per second for its owner. The first company to reach the chosen score, 4,500 by default, wins."],
    ["Conquest", "Take every enemy forward operating base and keep at least one of yours. There’s no time limit."],
    ["Holdout", "Keep control of Alder until time runs out, or finish early by taking every enemy base."],
    ["Breakthrough", "Take control of Thorn before the deadline, regardless of other enemy bases."],
  ],
}

export const systems = [
  {
    id: "orders", title: "Orders and reports",
    intro: "A squad keeps moving until it hears your order to halt.",
    scene: "The command map shows the last reported positions of friendly groups in Alder Reach.",
    notes: [
      ["Seen and heard", "Select a name to see when that person last saw something and when they heard about it. Another squad can confirm a report only if it recently saw the same person or vehicle."],
      ["What reaches your map", "A squad report can include older check-ins from individual people. A late sighting can’t overwrite a newer one."],
      ["Acknowledgment", "Group orders appear gold until acknowledged. Press <kbd>L</kbd> to open the radio log."],
      ["Command map", "Press <kbd>M</kbd> to view the latest reports. Old sightings stay where reported, become question marks and eventually disappear."],
      ["When the radio fails", "A runner can carry an outpost’s stock report back on foot."],
      ["After the battle", "Compare the reports each commander received in the two radio logs."],
    ],
  },
  {
    id: "people", title: "People",
    intro: "A kind teammate may leave their route to help someone in another squad.",
    scene: "Three members of the company walking across the field in their individual kit.",
    notes: [
      ["Personality", "Every soldier has one of five personalities. Experience increases composure regardless of personality."],
      ["Independent decisions", "Each person has their own route, observations and physical condition. A medic can interrupt a journey for an urgent case."],
      ["Individual view", "Select a person’s name to see what they know. Press <kbd>I</kbd> to follow them."],
      ["Fatigue", "Running tires people out. A tired recruit carrying a thermos can use it once while resting."],
      ["Regrouping", "Press <kbd>J</kbd> to locate the farthest member of a squad or <kbd>C</kbd> to regroup it."],
      ["Service records", "Each person keeps a service record of their last three reported milestones."],
    ],
  },
  {
    id: "logistics", title: "Logistics",
    intro: "Assign two people to research and your first squad must wait.",
    scene: "A loaded field supply truck in company colors.",
    notes: [
      ["Deliveries", "The first truck brings 90 supplies and six people. Later deliveries bring 90 supplies and three people."],
      ["Convoys", "Additional convoy trucks shorten the time between deliveries. The current load keeps its original arrival time."],
      ["Field supply", "Trucks choose a destination using reported shortages, cargo already on the way, priority and distance."],
      ["Missed deliveries", "A truck that returns undelivered restores its load to a surviving base and avoids that destination for a minute."],
      ["Expanding deliveries", "Research Bulk freight for 20 more supplies per truck, then Volunteers for one extra person."],
    ],
  },
  {
    id: "outposts", title: "Outposts",
    intro: "When the radio fails, a runner can bring the stock report back.",
    scene: "Scouts approach an outpost with a team on the way from FOB Alder.",
    notes: [
      ["Delivery priority", "Select an outpost to see which base supplies it, change its delivery priority or pause deliveries."],
      ["Reserved positions", "Requesting a team reserves its places while people walk to the outpost."],
      ["Stock reports", "A staffed outpost reports every 30 seconds. Research Stock reports to cut that to 15."],
      ["Supplying base", "Outposts draw supplies from the nearest base along their route back to the main base."],
    ],
  },
  {
    id: "construction", title: "Construction",
    intro: "Cancel a trench halfway through and the ground stays dug.",
    scene: "An excavator digging a bend in a trench, with the site’s progress visible.",
    notes: [
      ["Ground preparation", "Excavators level the ground before construction. Hold <kbd>Shift</kbd> while placing a building to queue the job."],
      ["Trenches", "Press <kbd>T</kbd> and drag to dig a trench. Trenches cost only work time and can join together."],
      ["Building reuse", "Adapting an existing building halves the supply cost, rounded up, and requires just one person."],
      ["New forward bases", "Each opens a recruitment queue, adds three unit slots and establishes a supply road."],
    ],
  },
  {
    id: "buildings", title: "Buildings",
    intro: "Convert a house into a medbay and save 32 supplies. A purpose-built clinic treats people faster.",
    scene: "The roof lifts to reveal the occupied upper floor of a farmhouse.",
    notes: [
      ["Building services", "Adapt houses, barns, mills and hangars to host one service each. A collapse cancels work and redirects people on the way."],
      ["Structural damage", "As condition falls below 75%, 50% and 25%, positions nearest the original damage close and their occupants move out."],
      ["Repairs", "Repair a damaged building for 35 supplies."],
    ],
  },
  {
    id: "recruitment", title: "Recruitment",
    intro: "Additional bases let you recruit multiple squads at the same time.",
    scene: "New recruits walking into the district from the edge of the map.",
    notes: [
      ["Your first squad", "Recruit a squad for 85 supplies and six people. Orders reserve supplies, people and a unit slot."],
      ["Parallel queues", "Queue up to four orders per base. Each base processes one at a time, so different bases can recruit simultaneously."],
      ["Rally points", "Press <kbd>G</kbd> to set where newly recruited units gather."],
      ["Refunds", "Losing a base refunds unfinished orders. A blocked exit holds up everyone behind the first group."],
    ],
  },
  {
    id: "research", title: "Research",
    intro: "Thirty studies span six branches. Three of them can cut medic dispatch from nine seconds to three.",
    scene: "The Recon branch of the research tree, with Signals selected.",
    notes: [
      ["Laboratories", "A laboratory costs 90 supplies and two people in Alder Reach and Frostmill. Dry Hollow and White Basin already have one."],
      ["Research progress", "Press <kbd>U</kbd> to open the research tree. A working lab earns one point per minute. Additional labs provide backup without increasing that rate."],
      ["Losing a lab", "If the last lab shuts down 50 seconds into earning a point, only ten seconds of work remain when research resumes."],
      ["Combining studies", "Dispatch, Rapid muster and Triage together cut the time to dispatch a medic from nine seconds to three."],
      ["Unlocking units", "Studies can unlock ambulances or speed construction. Unlocked units still cost resources."],
    ],
  },
  {
    id: "movement", title: "Movement and terrain",
    intro: "People can vault low barriers that vehicles must find a way around.",
    scene: "Footprints alongside parallel vehicle tracks in the snow.",
    notes: [
      ["On foot", "People can vault low barriers when moving through the district."],
      ["Ground vehicles", "The carrier has four wheels and the relay has six. Your tank has side skirts and your IFV has a rear ramp. The rival tank has exposed wheels and its IFV has two rear doors."],
      ["Support vehicles", "Your supply truck has a canvas cover. Rival trucks carry exposed crates. Both fleets use a pulse mark on ambulances and a crane on workshops."],
      ["Turning space", "Wheeled vehicles turn in arcs, while tracked excavators can pivot in place."],
      ["Snow", "Movement leaves visible tracks in the snow."],
      ["Changing pace", "Hold <kbd>Shift</kbd> and right-click to run. Vehicles keep their normal pace."],
    ],
  },
  {
    id: "recovery", title: "Recovery",
    intro: "A replacement starts with a new name and no experience.",
    scene: "A company medic carrying an injured teammate across the field.",
    notes: [
      ["Keeping pace", "One volunteer may slow down for an injured teammate. Both choose their own routes and keep moving through bottlenecks."],
      ["Getting back on foot", "Medics can carry injured people to care on their own. Treatment can restore mobility before full fitness."],
      ["Permanent losses", "Death is permanent. A replacement comes from your available pool of people."],
      ["Replacements", "Once the fallen person is recovered and the report arrives, a new recruit joins after ten quiet seconds at a supplied base."],
      ["Replacement costs", "The game rounds up one person’s share of the unit cost. Replacing a member of a six-person squad costs one person and 15 supplies."],
      ["Relief crews", "Medical research can halve the wait for replacements."],
    ],
  },
  {
    id: "sound", title: "Field sound",
    intro: "Clear the tree a bird is singing in and the birdsong stops.",
    scene: "A convoy follows the road past the mill toward the bridge.",
    notes: [
      ["Working machinery", "Digging arms add hydraulic sounds. Engines follow vehicle speed and distance, while tracks and tires sound different."],
      ["Environmental sound", "Individual trees carry birdsong. Smaller sounds recede as you zoom out."],
      ["Radio traffic", "Slow links add hiss. A second squad can confirm a sighting only if its own recent observations match."],
    ],
  },
  {
    id: "commander", title: "Rival commander",
    intro: "Your rival knows a town is contested before anyone reports who is there.",
    scene: "The resident force building up its base at FOB Thorn.",
    notes: [
      ["Shared rules", "The rival commander uses the same research system, pays the same prices and receives deliveries on the same schedule."],
      ["Town Control", "The commander counts groups already on the way before assigning more people to a town."],
      ["Difficulty", "Easy, Regular and Veteran change how quickly the commander reacts and how often it reviews its plans."],
      ["Limited information", "Like you, the rival makes decisions from its own reports and public objectives. Compare both sides’ last seven dispatches after a battle."],
      ["Past results", "In base modes, up to 24 outcomes shape the rival’s decisions near each objective. Failures carry more weight than successes and their influence fades over ten game minutes."],
    ],
  },
] as const satisfies readonly Chapter[]

export type SystemId = typeof systems[number]["id"]
export const groups: [string, SystemId[]][] = [
  ["Giving orders", ["orders", "commander"]],
  ["People in the field", ["people", "movement", "recovery", "sound"]],
  ["People and supplies", ["logistics", "outposts", "recruitment"]],
  ["Developing your base", ["construction", "buildings", "research"]],
]

// Follow the effects of each system into two others, independent of directory order.
export const related: Record<SystemId, [SystemId, SystemId]> = {
  orders: ["people", "outposts"], commander: ["orders", "recruitment"],
  people: ["movement", "recovery"], movement: ["people", "sound"],
  recovery: ["buildings", "recruitment"], sound: ["movement", "orders"],
  logistics: ["recruitment", "outposts"], outposts: ["logistics", "orders"],
  recruitment: ["logistics", "research"], construction: ["buildings", "recruitment"],
  buildings: ["construction", "recovery"], research: ["recovery", "logistics"],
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
    ["Report missing", "Even after someone has been recovered, the squad must wait for confirmation by radio."],
    ["At a supplied base", "With confirmation, the squad needs ten quiet seconds together before a replacement can join."],
    ["Relief crews", "Medical research cuts the wait to five seconds. The new recruit still costs one person and supplies."],
  ]],
  commander: ["How often can your rival change plans?", [
    ["Easy", "Every 10 seconds. The commander still checks what it can buy every five seconds."],
    ["Regular", "Every 7.5 seconds. Purchases stay on the same five-second schedule."],
    ["Veteran", "Every five seconds. Your rival reviews plans twice as often as on Easy, with the same prices and deliveries."],
  ], 1],
  logistics: ["Trucks in the convoy", [45, 36, 31, 28].map((seconds, i) => [
    String(i + 1), "Delivery every " + seconds + " seconds. " + (i ? "The faster schedule starts after the current load arrives." : "Your first delivery arrives after 15 seconds."),
  ])],
  outposts: ["Request a stock report", [
    ["By radio", "The outpost sends its latest count. Trucks use that report to decide where supplies are needed."],
    ["Signal lost", "An available runner leaves on foot. The count reflects what was in stock when they set off."],
    ["Signal restored", "If a newer radio report arrives first, the base ignores the runner’s older count."],
  ]],
  recruitment: ["Place a recruitment order", [
    ["Queue a squad", "Your base reserves the people, supplies and unit slot. It checks for space for every arriving person."],
    ["Exit blocked", "The whole queue waits. If the first group still can’t leave after 30 seconds, that order is refunded."],
    ["Finish research", "A faster dispatch time applies to subsequent orders. The current order keeps its original schedule."],
  ]],
  construction: ["Start a building project", [
    ["Excavator only", "An excavator can help with the first 40% of an eligible building. People must finish the job."],
    ["Add a crew", "Idle crews take available jobs and continue construction after the ground is ready."],
    ["Open a base", "The first two new forward bases also speed up communications across your company."],
  ]],
  buildings: ["Choose a medical facility", [
    ["Convert a house", "A medbay costs 33 supplies, needs one person and takes 55% of the normal construction work."],
    ["Build a clinic", "A clinic costs 65 supplies and two people. It treats patients 25% faster than a converted medbay."],
    ["Damaged house", "Below 25% integrity, you have to repair the building before you can convert it."],
  ]],
  research: ["Research branches", [
    ["Infantry", "Rapid muster cuts infantry wait time by 15%."],
    ["Armor", "Motorization cuts the wait for armor by 20%."],
    ["Recon", "Research Stock reports to hear from outposts twice as often."],
    ["Engineering", "Construction increases the work rate by 25%."],
    ["Logistics", "Volunteers adds one person to each delivery."],
    ["Medical", "Research Relief crews to halve replacement time."],
  ], 2],
}
