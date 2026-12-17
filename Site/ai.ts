import { mapImage } from "./guide.ts"

// The order and names match the five people in the formation capture.
const squad = [
  ["Bauer", "Careful", "Bauer looks twice and takes breaks sooner on long walks."],
  ["Park", "Steady", "Park adjusts gear when stopping and is more likely to slow down for an injured teammate."],
  ["Quinn", "Resolute", "Quinn squares their shoulders and starts with the highest composure of the five personalities."],
  ["Bell", "Impulsive", "Bell fidgets while standing and gains composure with experience, like every other soldier."],
  ["Silva", "Kind", "Silva looks back at others and may volunteer to help someone outside the squad."],
]

// Worked examples of People.PaceEscort with two equidistant, eligible non-leaders.
const situations = [
  ["Both rested", "Silva", "Silva volunteers. Kind soldiers are more inclined to help than Steady soldiers."],
  ["Silva is tired", "Park", "Park slows down instead. Silva is too tired to volunteer."],
  ["Both too tired", "", "Neither qualifies. Bell continues without assistance."],
]

const viewpoints = [
  ["Your squad", "Your infantry are at Salt Market. Their map shows what they’ve seen and what they’ve heard from others."],
  ["Rival commander", "The flag tells the rival that Salt Market is contested. It reveals nothing about who is there."],
  ["Report arrives", "If someone spots your infantry, the rival learns where they were at the time of the sighting. Old sightings fade from the map."],
]

export const demonstrations = [
  ["soldiers", "Soldiers", "people"],
  ["medics", "Rescue", "recovery"],
  ["reports", "Reports", "orders"],
  ["memory", "Rival AI", "commander"],
] as const

function frame(name: string, alt: string, width: number, height: number) {
  return `<picture><source type="image/avif" srcset="/media/ai/${name}.avif">
    <img src="/media/ai/${name}.webp" loading="lazy" width="${width}" height="${height}" alt="${alt}"></picture>`
}

function scene(id: string, description: string) {
  return `<video id="${id}" src="/media/ai/${id}.mp4" poster="/media/ai/${id}.webp"
    aria-label="${description}" muted playsinline preload="none"></video>
    <button class="playback" aria-controls="${id}" aria-label="Play clip">
      <svg width="22" height="22" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
        <path class="play-symbol" d="M6 3v18l14-9z"/><path class="pause-symbol" d="M5 4h5v16H5zm9 0h5v16h-5z"/>
      </svg>
    </button>`
}

export const intelligence = `
  <div id="ai">
    <nav class="chapters" aria-label="AI in action">
      <a href="#main" aria-label="Back to overview"><img src="/brand/insignia.svg" alt="" width="25" height="27"></a>
      ${demonstrations.map(([id, label])=>`<a href="#${id}">${label}</a>`).join("")}
      <a href="/systems/">All systems</a>
    </nav>

    <section id="soldiers" class="feature unit">
      <div class="feature-heading">
        <h2>The AI behind every soldier</h2>
        <div class="toggle-mode" role="group" aria-label="Squad example">
          <button aria-pressed="true" aria-controls="profiles">Inspect soldiers</button>
          <button aria-pressed="false" aria-controls="volunteer">Help Bell</button>
        </div>
      </div>
      <div class="cast">
        <div id="profiles"><p>Select a soldier to see how their personality affects their decisions.</p></div>
        <div id="volunteer" hidden>
          <p>Bell is injured but can still walk. If Park and Silva are equally close, who slows down for Bell?</p>
          <div class="views" role="group" aria-label="Change who is tired">
            ${situations.map(([label,helper],i)=>`<button data-helper="${helper}" aria-pressed="${i===0}" aria-controls="result-${i}">${label}</button>`).join("")}
          </div>
        </div>
        <div class="formation recording">
          ${scene("formation", "Five squad members walk and stop together. Each settles into a different habit.")}
          <div class="names" role="group" aria-label="Choose a soldier">
            ${squad.map(([name, trait],i)=>`<button data-name="${name}" aria-label="${name} ${trait}" aria-pressed="${i===4}" aria-controls="person-${i}">
              <strong>${name}</strong><span>${trait}</span></button>`).join("")}
          </div>
        </div>
        <div class="selection">
          <div aria-live="polite" aria-atomic="true">
            <div class="profiles">${squad.map(([, ,why],i)=>`
              <p id="person-${i}" ${i===4 ? "" : "hidden"}>${why}</p>`).join("")}</div>
            <div class="volunteers" hidden>${situations.map(([, ,why],i)=>`
              <p id="result-${i}" ${i ? "hidden" : ""}>${why}</p>`).join("")}</div>
          </div>
          <a href="/systems/people/">Explore people</a>
        </div>
      </div>
    </section>

    <section id="medics" class="feature pair">
      <div class="recording rescue">
        ${scene("rescue", "A medic kneels beside Bell, lifts Bell and carries them across the field.")}
      </div>
      <div class="brief">
        <h2>A medic changes course</h2>
        <p>Medics can interrupt a journey to help someone without another order from you.</p>
        <p>Here, Silva carries Bell. The service record names both soldiers and logs when it happened.</p>
        ${frame("silva", "Corporal Silva’s service record reads Joined unit at 06:40:00, Carried Bell at 06:40:03.",610,146)}
        <a href="/systems/recovery/">Explore recovery</a>
      </div>
    </section>

    <section id="reports" class="feature pair intelligence">
      <div class="brief">
        <h2>Everyone has their own map</h2>
        <p>Salt Market is contested. Switch views to see what each side knows.</p>
        <div class="views" role="group" aria-label="Compare the information available">
          ${viewpoints.map(([name],i)=>`<button aria-controls="view-${i}" aria-pressed="${i===0}">${name}</button>`).join("")}
        </div>
        <div class="dispatch" aria-live="polite">
          ${viewpoints.map(([,text],i)=>`<p id="view-${i}" ${i?"hidden":""}>${text}</p>`).join("")}
        </div>
        <a href="/systems/orders/">Explore reports</a>
      </div>
      <div class="chart">
        <picture><img src="${mapImage}" loading="lazy" alt="Salt Market in the middle of the salt flats on Red Salt."></picture>
        <div class="report-map" aria-hidden="true">
          <picture><img src="${mapImage}" loading="lazy" alt=""></picture>
          <span class="sighting" style="left:55%">Infantry · Last seen</span>
        </div>
        <div class="report-map" style="visibility:visible" aria-hidden="true">
          <span class="flag" style="left:50%;bottom:calc(50% + 13px)">Salt Market<small>Contested</small></span>
        </div>
      </div>
    </section>

    <section id="memory" class="feature pair">
      <div class="memory-panel">
        <div class="day"><img src="${mapImage}" loading="lazy" alt="" style="transform:none;opacity:calc(1 - var(--minute,0) / 10)"></div>
        <div class="time">
          <label for="elapsed">Remaining influence of one failure</label>
          <output for="elapsed">100%</output>
          <input type="range" id="elapsed" min="0" max="10" value="0" step="1" aria-label="Game minutes since the failure" aria-valuetext="Just now, 100% influence remaining">
          <div aria-hidden="true"><span>Now</span><span>5 min</span><span>10 min</span></div>
        </div>
      </div>
      <div class="brief">
        <h2>Your rival remembers what went wrong</h2>
        <p>In base modes like Conquest, the opposing AI remembers up to 24 outcomes. A failure weighs 3.25 times as much as a success.</p>
        <p>Move the clock forward. The effect on similar decisions near that objective fades to zero over ten minutes of game time.</p>
        <a href="/systems/commander/">Explore the rival commander</a>
      </div>
    </section>
  </div>`
