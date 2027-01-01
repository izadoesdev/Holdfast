// Run `node Site/build.ts` with Node 24.12+ and serve Builds/Site at the web root.
// The site is self-contained. Configure the static host to serve 404.html on misses.
import { createHash } from "node:crypto"
import { stripTypeScriptTypes } from "node:module"
import { copyFileSync, mkdirSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs"
import { join } from "node:path"
import { redSalt, mapImage, opening, guide, modes, pitch, systems, examples, groups, related, type Chapter, type SystemId } from "./guide.ts"

const out = join(import.meta.dirname, "../Builds/Site")
// Builds/Site belongs exclusively to this generator. Removed pages and assets must
// disappear on the next build, even when the previous build used a different manifest.
const kit = ["insignia.svg", "wordmark.svg", "icon-180.png", "icon-512.png", "cover.jpg", "holdfast-brand.zip"]
const media = ["OFL.txt", "barlow-500.woff2", "barlow-700.woff2", "ambience.mp3", "radio.mp3", "convoy.mp3", "red-salt.webp"]
for (const chapter of [guide, modes, ...systems]) {
  media.push(`field/${chapter.id}.avif`, `field/${chapter.id}.webp`)
  if (chapter !== guide && chapter !== modes) media.push(`field/${chapter.id}-thumb.webp`)
}
const assets = ["site.css", ...kit.map(file => "brand/" + file), ...media.map(file => "media/" + file)]
for (const name of assets) {
  const file = statSync(join(import.meta.dirname, name))
  if (!file.isFile() || !file.size) throw new Error(`Missing or empty site asset: ${name}`)
}
rmSync(out, { recursive: true, force: true })
for (const name of assets) {
  mkdirSync(join(out, name, ".."), { recursive: true })
  copyFileSync(join(import.meta.dirname, name), join(out, name))
}

const client = readFileSync(join(import.meta.dirname, "site.ts"), "utf8")
writeFileSync(join(out, "site.js"), stripTypeScriptTypes(client))

function asset(name: string) {
  const version = createHash("sha256").update(readFileSync(join(out, name))).digest("hex").slice(0, 12)
  return `/${name}?v=${version}`
}
const brand = Object.fromEntries(kit.map(name => [name, asset("brand/" + name)]))
const stylesheet = asset("site.css")
const script = asset("site.js")

const symbols = {
  next: "M3 12h17m-7-7 7 7-7 7",
  left: "m15 5-7 7 7 7",
  right: "m9 5 7 7-7 7",
  close: "M5 5l14 14M5 19 19 5",
  menu: "M2 6h20M2 12h20M2 18h20",
  map: "m2 6 7-3 6 3 7-3v15l-7 3-6-3-7 3zM9 3v15m6-12v15",
  expand: "M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6",
  person: "M16 6a4 4 0 1 1-8 0 4 4 0 1 1 8 0ZM4 22v-3c0-4 3-6 8-6s8 2 8 6v3Z",
  download: "M12 2v13m-5-5 5 5 5-5M3 16v5h18v-5",
}
function icon(name: keyof typeof symbols) {
  return `<svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><path d="${symbols[name]}"/></svg>`
}

const paths = [
  ["/guide/", "First battle"], ["/lan/", "Set up LAN"], ["/game-modes/", "How to win"],
  ["/systems/", "Field guide"], ["/districts/", redSalt.name],
]
const logo = `<a class="logo" href="/" aria-label="Holdfast home"><img src="${brand["insignia.svg"]}" width="44" height="44" alt=""><img src="${brand["wordmark.svg"]}" width="142" height="23" alt="Holdfast"></a>`
const brandLink = '<a href="/brand/">Brand kit</a>'
const releases = '<a href="https://github.com/izadoesdev/Holdfast/releases">Releases</a>'
const close = `<button class="close" aria-label="Close">${icon("close")}</button>`
const mapPicture = `<picture><img src="${asset(mapImage.slice(1))}" width="${redSalt.width}" height="${redSalt.height}" alt="${redSalt.landscape}"></picture>`
const stripTags = (value: string) => value.replace(/<[^>]*>/g, "")

function render(url: string, title: string, summary: string, body: string) {
  const home = url === "/"
  const nav = paths.map(([path, text]) => {
    const active = url === path || (path === "/systems/" && url.startsWith(path))
    return `<a href="${path}"${active ? ' aria-current="page"' : ''}>${text}</a>`
  }).join("")
  const pageTitle = home ? "Holdfast — Real-time strategy on Red Salt" : `${title} — Holdfast`
  const html = `<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <meta name="theme-color" content="#181613">
  <title>${pageTitle}</title>
  <meta name="description" content="${stripTags(summary)}">
  <meta property="og:title" content="${pageTitle}">
  <meta property="og:description" content="${stripTags(summary)}">
  <meta property="og:image" content="${brand["cover.jpg"]}">
  <meta property="og:image:alt" content="Holdfast infantry and a supply truck crossing Salt Market">
  <meta property="og:image:width" content="1280">
  <meta property="og:image:height" content="640">
  <meta property="og:type" content="website">
  <meta name="twitter:card" content="summary_large_image">
  <link rel="icon" type="image/svg+xml" href="${brand["insignia.svg"]}">
  <link rel="apple-touch-icon" href="${brand["icon-180.png"]}">
  ${home ? `<link rel="preload" as="image" type="image/avif" href="${asset("media/field/movement.avif")}" fetchpriority="high">` : ""}
  <link rel="preload" as="font" type="font/woff2" crossorigin href="/media/barlow-700.woff2">
  <link rel="preload" as="font" type="font/woff2" crossorigin href="/media/barlow-500.woff2">
  <link rel="stylesheet" href="${stylesheet}">
  <script src="${script}" defer></script>
</head>
<body class="${home ? "cover" : "inside"}">
  <a class="skip" href="#main">Skip to content</a>
  <header>
    ${logo}
    <nav aria-label="Main" id="menu">${nav}${releases}</nav>
    <div class="tools">
      <button id="sound" aria-label="Ambient sound" aria-pressed="false" title="Enable ambient sound">
        <span class="wave" aria-hidden="true"><i></i><i></i><i></i><i></i><i></i></span><span>Sound off</span>
      </button>
      <button id="toggle" aria-label="Menu" aria-expanded="false" aria-controls="menu">${icon("menu")}${icon("close")}</button>
    </div>
    <audio src="/media/ambience.mp3" loop preload="none"></audio>
  </header>
  <main id="main">${body}</main>
  <footer>${logo}<a href="/systems/">Field guide</a>${brandLink}${releases}</footer>
  <div role="status" id="status"></div>
</body></html>`
  const file = url === "/404.html" ? "404.html" : join(url, "index.html")
  const target = join(out, file)
  mkdirSync(join(target, ".."), { recursive: true })
  writeFileSync(target, html)
}

render("/", "Holdfast", pitch, `
  <section class="hero">
    ${fieldImage(systems.find(s => s.id === "movement")!)}
    <div class="intro">
      <h1>Command your squads across Red Salt</h1>
      <p>${pitch}</p>
      <div class="actions"><a class="band" href="/guide/">First battle guide</a><a class="outline" href="/lan/">Set up LAN</a></div>
      <p class="version">Guide for Holdfast 1.6.1 · ${releases}</p>
    </div>
    <a class="location" href="/districts/">${icon("map")} Explore Red Salt</a>
  </section>
  <section class="feature">
    ${fieldImage(systems.find(s => s.id === "buildings")!)}
    <div><h2>Choose between recruiting six more soldiers and staffing buildings.</h2>
      <a class="band" href="/guide/#delivery">Try the first delivery</a>
      <a href="/systems/logistics/">How supplies work</a>
    </div>
  </section>
  <div id="ai">${links("Command decisions", ["orders", "people", "recovery", "commander"])}</div>
  ${pager("/game-modes/", "How to win", "/systems/", "All systems")}`)

render("/lan/", "Set up LAN", "Host or join a Holdfast battle with two to four players on the same local network.", `
  <article class="directory lan">
    <h1>Set up LAN</h1>
    <p class="lead">Use the same desktop build on two to four computers on the same local network. Browser play is solo only.</p>
    <div class="pair">
      <section><h2>Host a game</h2><ol>
        <li>Open <strong>Local multiplayer</strong> and choose <strong>Set up game</strong>.</li>
        <li>Choose the rules and select <strong>Host game</strong>. Check who controls each army. AI takes empty armies.</li>
        <li>Once all guests are ready, select <strong>Start battle</strong>. Leaving as host ends the match.</li>
      </ol></section>
      <section><h2>Join a game</h2><ol>
        <li>Open <strong>Local multiplayer</strong>. Select the host’s game or press <kbd>F5</kbd> to scan again.</li>
        <li>For a direct connection, ask the host to choose <strong>Copy address</strong>. Paste it and choose <strong>Join</strong>.</li>
        <li>Check your army and press <strong>Ready</strong>. Check again after any change to teams or rules.</li>
      </ol></section>
    </div>
    <div class="notes">
      <section><h2>Choose teams</h2><p>Co-op shares orders and supplies. Split teams divides players between two armies. Free-for-all gives each player an army. For three or four armies, use Town Control or Conquest.</p></section>
      <section><h2>Can’t find the host?</h2><p>Check the build on each computer and allow local network access. The game uses TCP 47621 and discovery uses UDP 47621. If the host sees “This computer only”, check the network and copy the new address.</p></section>
      <section><h2>Pause or reconnect</h2><p>Opening a menu leaves the battle running. Press <kbd>Space</kbd> to request a pause. A majority must agree. Guests can choose <strong>Reconnect</strong> after a disconnect.</p></section>
    </div>
  </article>${pager("/guide/", "First battle", "/game-modes/", "How to win")}`)

function fieldImage(chapter: Chapter) {
  const wide = chapter.id === "movement" || chapter.id === "buildings"
  const prices = chapter.id === "recruitment" || chapter.id === "outposts"
  return `<picture${prices ? " data-prices" : ""}><source type="image/avif" srcset="${asset(`media/field/${chapter.id}.avif`)}">
    <img width="${wide ? 1920 : 1440}" height="${wide ? 1080 : 900}" src="${asset(`media/field/${chapter.id}.webp`)}" alt="${chapter.scene}">
  </picture>`
}

function zoom(image: string, label: string) {
  return `<button class="zoom" aria-label="Enlarge ${label}">${image}${icon("expand")}</button>
    <dialog aria-label="${label}">${close}<div class="detail">${image}</div></dialog>`
}

function entry(id: SystemId) {
  const chapter: Chapter = systems.find(s => s.id === id)!
  return `<a href="/systems/${id}/">
    <img width="120" height="75" loading="lazy" src="${asset(`media/field/${id}-thumb.webp`)}" alt="">
    <span><strong>${chapter.title}</strong><small>${stripTags(chapter.intro)}</small></span>${icon("right")}
  </a>`
}

function links(title: string, ids: SystemId[]) {
  return `<section class="collection"><h2>${title}</h2><div class="entries">${ids.map(entry).join("")}</div></section>`
}
function notes(chapter: Chapter) {
  return chapter.notes.map(([heading, text]) => `<section><h2>${heading}</h2><p>${text}</p></section>`).join("")
}
function pager(path: string, label: string, next: string, nextLabel: string) {
  return `<nav class="turn" aria-label="Field guide"><a href="${path}">${icon("left")}${label}</a>
    <a class="band" href="${next}">${nextLabel} ${icon("next")}</a></nav>`
}

const { width, height, towns } = redSalt
const { home } = JSON.parse(readFileSync(join(import.meta.dirname, "../Assets/Resources/Field/RedSalt.json"), "utf8"))
const [firstTown, firstX, firstY] = towns[0]
const steps = ["Choose a town", "First delivery", "Next delivery"]
render("/guide/", guide.title, guide.intro, `
  <article class="lesson">
    <h1>Your first minute</h1>
    <p class="lead">${guide.intro}</p>
    <noscript><p>The interactive exercise needs JavaScript. <a href="#instructions">Read the first orders</a> or <a href="/systems/logistics/">check delivery times</a>.</p></noscript>
    <div class="exercise" id="delivery" data-opening='${JSON.stringify(opening)}'>
      <div class="board">
        <div class="map">
          ${mapPicture}
          <svg viewBox="0 0 ${width} ${height}" aria-hidden="true">
            <line x1="${home.x}" y1="${height-home.y}" x2="${firstX}" y2="${height-firstY}" vector-effect="non-scaling-stroke"/>
          </svg>
          ${towns.map(([name,x,y],i) => `<button style="left:${100*x/width}%;top:${100*(height-y)/height}%" data-town="${name}" data-x="${x}" data-y="${height-y}" aria-label="${name}" title="${name}" aria-pressed="${i===0}"><span>${name}</span></button>`).join("")}
        </div>
        <div class="allocation" hidden>
          ${fieldImage(systems.find(s=>s.id==="logistics")!)}
          <div class="roster">
            <div aria-hidden="true">${icon("person").repeat(9)}</div>
            <span></span>
          </div>
        </div>
        <div class="stock" aria-live="polite" aria-atomic="true"><span>Time <b>00:00</b></span><span>Supplies <b>${opening.start}</b></span><span>People free <b>0</b></span></div>
      </div>
      <div class="decisions">
        <ol>${steps.map((step,i)=>`<li${i ? "" : ' aria-current="step"'}>${step}</li>`).join("")}</ol>
        <div class="stage">
          <h2>Claim your first town</h2>
          <p>Choose one of the five towns. Send both squads to take separate blocks. Hold each block for 20 seconds without opposition.</p>
          <button class="band" data-action="send"><span>Send both squads to ${firstTown}</span>${icon("next")}</button>
        </div>
        <div class="stage" hidden>
          <h2>Spend your first delivery</h2>
          <p>Both squads have orders to reach <strong class="target"></strong>. Your first truck brings ${opening.delivery} supplies and six people. Who gets them?</p>
          <div class="orders">
            <button data-action="squad">Recruit a squad<small>${opening.squad} supplies · 6 people</small></button>
            <button data-action="bunkhouse">Build a bunkhouse<small>${opening.bunkhouse} supplies · 2 people</small></button>
          </div>
        </div>
        <div class="stage" hidden>
          <h2 class="result"></h2><p class="effect"></p>
          <button class="band" data-action="advance">Next delivery ${icon("next")}</button>
          <button class="undo" data-action="rethink">Change decision</button>
        </div>
        <div class="stage" hidden>
          <h2>Three more people arrive</h2>
          <p>After 45 seconds, another truck brings three people and ${opening.delivery} supplies. You can now afford the option you skipped.</p>
          <button class="band" data-action="finish"><span></span>${icon("next")}</button>
        </div>
        <div class="stage" hidden>
          <h2>One person left</h2>
          <p>You’ve paid for a squad and a bunkhouse. New recruits, replacements and base staff all draw from the same pool.</p>
          <a class="band" href="/systems/logistics/">How supplies work ${icon("next")}</a>
        </div>
        <button class="undo" data-action="reset" hidden>Start over</button>
      </div>
    </div>
  </article>
  <section class="basics" id="instructions"><div><h2>How to play</h2></div>
    <div class="start"><div class="notes">${notes(guide)}</div>${fieldImage(guide)}</div></section>
  ${pager("/", "Overview", "/game-modes/", "How to win")}`)

function spread(chapter: Chapter, extra: string, footer: string) {
  const prefix = chapter === modes ? "/" : "/systems/"
  render(`${prefix}${chapter.id}/`, chapter.title, chapter.intro, `
    <article class="spread">
      <div class="chapter">
        <h1>${chapter.title}</h1>
        <p class="lead">${chapter.intro}</p>
        <div class="notes">${notes(chapter)}</div>
      </div>
      <div class="illustration">
        ${zoom(fieldImage(chapter), chapter.title + " gameplay")}
        ${extra}
      </div>
    </article>${footer}`)
}

// The examples show the outcomes of game settings, without running a simulation.
function choice(title: string, values: [string, string][], initial = 0) {
  return `<fieldset><legend>${title}</legend>
    <div class="options">${values.map(([name, result], i) => `<label><input type="radio" name="example" value="${result}" ${i===initial ? "checked" : ""}><span>${name}</span></label>`).join("")}</div>
    <output aria-live="polite">${values[initial][1]}</output></fieldset>`
}

function listen(file: string, label: string, description: string) {
  return `<button class="listen"><span class="play"></span>${label}</button>
    <audio controls hidden preload="none" src="/media/${file}.mp3" aria-label="${description}"></audio>`
}

const audio = {
  orders: `<section class="aside"><h2>Squad radio</h2>
    ${listen("radio", "Play radio exchange", "A squad acknowledges an order and calls for help")}
    <details><summary>Radio transcript</summary>
      <p><strong>Command</strong> Squad One, Command, move up, now.</p>
      <p><strong>Squad 01</strong> Squad One. Copy that, heading out.</p>
      <p><strong>Squad 01</strong> Command, Squad One. Set. In position.</p>
      <p><strong>Squad 01</strong> Command, Squad One. Multiple wounded, need help with them!</p>
      <p><strong>Medic 01</strong> Squad One, Medic One. Medics hear you. Get them into cover.</p>
    </details></section>`,
  sound: `<section class="aside"><h2>Listen to a passing convoy</h2>
    <p>As the convoy crosses from left to right, its engine sounds move between your speakers.</p>
    ${listen("convoy", "Play convoy audio", "24 seconds of vehicle engines and track noise as a convoy passes the camera")}</section>`,
}

spread(modes, `
  <section class="score">
    <h2>One minute of Town Control</h2>
    <p>You hold two towns and your rival holds two. What happens at Salt Market?</p>
    <div><span>You</span><meter aria-label="Your points" min="0" max="300" value="180"></meter><b>+180</b></div>
    <div><span>Rival</span><meter aria-label="Rival points" min="0" max="300" value="120"></meter><b>+120</b></div>
    ${choice("Your third town", [
      ["Lead 2–1", "You hold the bazaar and caravanserai. A fight on the fourth street leaves your lead intact. You gain 60 points on your rival."],
      ["Tied 2–2", "Your rival takes the fourth block. Salt Market pays neither army. Both sides earn 120 points from their other towns."],
      ["Withdraw", "Your squads leave two blocks empty. With nobody challenging, they count for another 45 seconds. You finish the minute 45 points ahead."],
    ])}
  </section>`, `
  <div class="rules">
    <section class="aside"><h2>Claiming towns</h2><p>Two fit soldiers from one infantry, gunner, anti-tank or marksman squad claim a neutral block in 20 seconds. Allow another 20 seconds to clear enemy control first.</p>
    <p>Each squad counts in one block. Medics, mortar crews and drone crews can defend or contest it.</p></section>
    <section class="aside"><h2>Base capture</h2><p>Only combat squads can take or retake a base. A raid stalls recruitment. An unguarded base falls in 20 seconds. Only Conquest lets you seize the starting headquarters.</p></section>
  </div>${pager("/guide/", "How to play", "/systems/", "Explore systems")}`)

for (const chapter of systems) {
  const id = chapter.id
  const demo = id === "sound" ? audio.sound : choice(...examples[id])
  spread(chapter, demo + (id === "orders" ? audio.orders : ""),
    links("Connected systems", related[id]) + pager("/systems/", "All systems", "/guide/", "First minute"))
}

const systemsIntro = "Follow <a href='/systems/orders/'>an order</a> from your map to the people in the field, or see how <a href='/systems/logistics/'>a delivery</a> changes what you can build."
render("/systems/", "Systems", systemsIntro, `
  <div class="directory"><h1>Field guide</h1>
    <p class="lead">${systemsIntro}</p>
    <nav class="topics" aria-label="Explore systems">
      ${groups.map(([title],i)=>`<a href="#topic-${i}">${title}</a>`).join("")}
    </nav>
    ${groups.map(([title, ids],i)=>`<div id="topic-${i}">${links(title,ids)}</div>`).join("")}
  </div>${pager("/guide/", "How to play", "/districts/", redSalt.name)}`)

render("/districts/", redSalt.name, redSalt.description, `
  <article class="spread" id="${redSalt.id}">
    <div class="chapter">
      <h1>${redSalt.name}</h1>
      <p class="lead">${redSalt.description}</p>
      <div class="notes">
        <section><h2>Starting positions</h2><p>FOB Alder is in the southwest and FOB Thorn in the northeast. In Breakthrough, Alder’s three squads start near Salt Market.</p></section>
        <section><h2>Salt Market</h2><p>Troops can enter 91 buildings within 135 m of the market centre. Check the block boundaries on the map before choosing a garrison.</p></section>
        <section><h2>Five towns</h2><p>Each has four blocks. In Town Control, select two squads and right-click a town beside the score to spread them across its streets. Left-click to look there.</p></section>
      </div>
    </div>
    <div class="illustration">${zoom(mapPicture, "Red Salt map")}</div>
  </article>${pager("/systems/", "All systems", "/guide/", "Your first minute")}`)

render("/brand/", "Brand kit", "Download the Holdfast crest, wordmark, icons and Red Salt cover.", `
  <div class="directory brand">
    <div class="downloads"><h1>Brand kit</h1><a class="band" href="${brand["holdfast-brand.zip"]}" download>Download all ${icon("download")}</a></div>
    <a class="banner" href="${brand["cover.jpg"]}" download><img src="${brand["cover.jpg"]}" width="1280" height="640" alt="Download the Holdfast cover for Red Salt, 1280 × 640 JPEG"></a>
    <div class="marks">
      ${[["insignia.svg","Crest · SVG"], ["wordmark.svg","Wordmark · SVG"], ["icon-512.png","Icon · 512 px"], ["icon-180.png","Icon · 180 px"]].map(([file, label]) =>
        `<a href="${brand[file]}" download><span><img src="${brand[file]}" alt=""></span>${label} ${icon("download")}</a>`).join("")}
    </div>
    <h2>Interface colours</h2>
    <div class="swatches">${["#181613","#F7F3E7","#BEB5A4","#FFBE58","#FF923F","#62E1CD","#FF8388","#897964"].map(color => `<span style="--sample:${color}">${color}</span>`).join("")}</div>
    <p>Barlow Semi Condensed · Medium and Bold · <a href="/media/OFL.txt">Font licence</a></p>
  </div>`)

render("/404.html","Page not found","We couldn’t find the page you were looking for.",`
  <div class="directory"><h1>Page not found</h1><p class="lead">We couldn’t find the page you were looking for.</p>
    <a class="band" href="/">Back to overview ${icon("next")}</a></div>`)
