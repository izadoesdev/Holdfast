const menuButton = document.querySelector<HTMLButtonElement>("#toggle")!
const header = document.querySelector("header")!
function menu(open: boolean) {
  menuButton.setAttribute("aria-expanded", String(open))
  if (open) header.querySelector<HTMLAnchorElement>("#menu a")!.focus()
}

menuButton.addEventListener("click", () => menu(menuButton.getAttribute("aria-expanded") !== "true"))
document.addEventListener("click", event => {
  if (event.target instanceof Node && !menuButton.contains(event.target)) menu(false)
})
header.addEventListener("focusout", event => {
  if (!(event.relatedTarget instanceof Node && header.contains(event.relatedTarget))) menu(false)
})
document.addEventListener("keydown", event => {
  if (event.key === "Escape" && menuButton.getAttribute("aria-expanded") === "true") {
    menu(false)
    menuButton.focus()
  }
})

const statusBox = document.querySelector("#status")!
let clearStatus: number | undefined
function notify(message: string) {
  statusBox.textContent = message
  clearTimeout(clearStatus)
  clearStatus = window.setTimeout(() => { statusBox.textContent = "" }, 5000)
}

// A supported AVIF can still fail to transfer. Retry the same shot as WebP.
for (const image of document.querySelectorAll<HTMLImageElement>("picture img")) {
  function fallback() {
    image.parentElement?.querySelector("source")?.remove()
  }
  if (image.complete && !image.naturalWidth) fallback()
  else image.addEventListener("error", fallback, { once: true })
}

const sound = document.querySelector<HTMLButtonElement>("#sound")!
const ambience = document.querySelector<HTMLAudioElement>("header audio")!
const sample = document.querySelector<HTMLAudioElement>("main audio")
sample?.addEventListener("play", () => ambience.pause())
sample?.addEventListener("pause", () => {
  if (enabled && !document.hidden) playAmbience()
})
const listen = document.querySelector<HTMLButtonElement>(".listen")
if (listen && sample) {
  listen.addEventListener("click", async () => {
    if (sample.error) sample.load()
    listen.hidden = true
    sample.hidden = false
    sample.focus({preventScroll:true})
    try {
      await sample.play()
    } catch {
      sample.hidden = true
      listen.hidden = false
      listen.focus({preventScroll:true})
      notify("Audio couldn’t load. Try again.")
    }
  })
}
let enabled = false
function updateSound(on: boolean) {
  enabled = on
  sound.setAttribute("aria-pressed", String(on))
  sound.lastElementChild!.textContent = on ? "Sound on" : "Sound off"
  sound.title = on ? "Mute ambient sound" : "Enable ambient sound"
  try { sessionStorage.setItem("ambience", String(on)) } catch {}
}

async function playAmbience() {
  if (sample && !sample.paused) return
  try {
    await ambience.play()
  } catch (error) {
    if (error instanceof DOMException && error.name === "AbortError") return
    updateSound(false)
    if (!(error instanceof DOMException && error.name === "NotAllowedError")) notify("Ambient sound couldn’t load. Try again.")
  }
}

sound.addEventListener("click", () => {
  updateSound(!enabled)
  if (enabled) {
    if (ambience.error) ambience.load()
    playAmbience()
  } else ambience.pause()
})
try {
  if (sessionStorage.getItem("ambience") === "true") {
    updateSound(true)
    if (!document.hidden) playAmbience()
  }
} catch {}
document.addEventListener("visibilitychange", () => {
  if (document.hidden) {
    ambience.pause()
    sample?.pause()
  }
  else if (enabled) playAmbience()
})

const dialog = document.querySelector("dialog")
if (dialog) {
  document.querySelector(".zoom")!.addEventListener("click", () => {
    dialog.showModal()
    const detail = dialog.querySelector(".detail")!
    // On narrow screens the price panel sits outside a centered crop.
    detail.scrollLeft = (detail.scrollWidth - detail.clientWidth) * (detail.querySelector("[data-prices]") ? 1 : 0.5)
  })
  dialog.querySelector(".close")!.addEventListener("click", () => dialog.close())
  dialog.addEventListener("click", event => {
    if (event.target === dialog) dialog.close()
  })
}

const options = document.querySelector("fieldset")
if (options) options.addEventListener("change", event => {
  if (!(event.target instanceof HTMLInputElement)) return
  options.querySelector("output")!.value = event.target.value
  const meter = document.querySelector(".score meter")
  if (meter instanceof HTMLMeterElement) {
    const index = [...options.querySelectorAll("input")].indexOf(event.target)
    meter.value = 120 + [60, 0, 45][index]
    meter.nextElementSibling!.textContent = "+" + meter.value
  }
})

// A worked example of Town Control with standard deliveries on Red Salt.
function walkthrough(lesson: Element) {
  const opening: typeof import("./guide.ts").opening = JSON.parse(lesson.getAttribute("data-opening")!)
  const towns = lesson.querySelectorAll<HTMLButtonElement>("[data-town]")
  const route = lesson.querySelector("line")!
  const stages = lesson.querySelectorAll<HTMLElement>(".stage")
  const [clock, supplies, people] = lesson.querySelectorAll(".stock b")
  const send = lesson.querySelector('[data-action="send"] span')!
  const reset = lesson.querySelector<HTMLButtonElement>('[data-action="reset"]')!
  let squadFirst = false

  function selectTown(town: HTMLButtonElement) {
    const { x, y, town: name } = town.dataset
    route.setAttribute("x2", x!)
    route.setAttribute("y2", y!)
    for (const marker of towns) marker.setAttribute("aria-pressed", String(marker === town))
    send.textContent = "Send both squads to " + name
    lesson.querySelector(".target")!.textContent = name!
  }
  for (const town of towns) town.addEventListener("click", () => selectTown(town))
  selectTown(towns[0])

  function advance(index: number) {
    const first = index === 0
    const secondTruck = index >= 3
    const hasSquad = (index >= 2 && squadFirst) || index === 4
    const hasBunkhouse = (index >= 2 && !squadFirst) || index === 4
    const available = first ? 0 : secondTruck ? 9 : 6
    const total = opening.start + (first ? 0 : secondTruck ? 2 : 1) * opening.delivery
    clock.textContent = first ? "00:00" : secondTruck ? "01:00" : "00:15"
    supplies.textContent = String(total - (hasSquad ? opening.squad : 0) - (hasBunkhouse ? opening.bunkhouse : 0))
    people.textContent = String(available - (hasSquad ? 6 : 0) - (hasBunkhouse ? 2 : 0))
    lesson.querySelector<HTMLElement>(".map")!.hidden = !first
    lesson.querySelector<HTMLElement>(".allocation")!.hidden = first
    const staff = hasBunkhouse ? 2 : 0
    const recruits = hasSquad ? 6 : 0
    lesson.querySelectorAll<SVGElement>(".roster svg").forEach((person, i) => {
      person.classList.toggle("absent", i >= available)
      person.classList.toggle("assigned", i < staff + recruits)
    })
    lesson.querySelector(".roster span")!.textContent = [
      recruits && "6 in squad", staff && "2 in bunkhouse", people.textContent + " available",
    ].filter(Boolean).join(" · ")
    reset.hidden = first
    lesson.querySelectorAll("li").forEach((item, i) => {
      if (i === (first ? 0 : secondTruck ? 2 : 1)) item.setAttribute("aria-current", "step")
      else item.removeAttribute("aria-current")
    })
    stages.forEach((stage, i) => { stage.hidden = index !== i })
    const title = stages[index].querySelector("h2")!
    title.tabIndex = -1
    title.focus({preventScroll: true})
    const box = lesson.getBoundingClientRect()
    if (box.top < 0 || box.bottom > innerHeight) {
      const target = box.height > innerHeight ? lesson.querySelector(".stock")! : lesson
      target.scrollIntoView({block:"start"})
    }
  }

  if (location.hash === "#delivery") advance(1)

  lesson.addEventListener("click", event => {
    const action = event.target instanceof Element && event.target.closest("button")?.dataset.action
    switch (action) {
      case "send":
      case "rethink": advance(1); break
      case "squad":
      case "bunkhouse":
        squadFirst = action === "squad"
        lesson.querySelector(".result")!.textContent = squadFirst ? "All six join the squad" : "Two people staff the bunkhouse"
        lesson.querySelector(".effect")!.textContent = squadFirst
          ? "Your recruits start walking in from the map edge 16 seconds later. You have nobody left to staff a bunkhouse."
          : `Once the bunkhouse stands, every truck brings ${opening.recruits} more people. Four people are still available. You need two more before you can recruit a full squad.`
        lesson.querySelector('[data-action="finish"] span')!.textContent = squadFirst ? "Build a bunkhouse" : "Recruit a squad"
        advance(2)
        break
      case "advance": advance(3); break
      case "finish": advance(4); break
      case "reset": selectTown(towns[0]); advance(0); break
    }
  })
}

const exercise = document.querySelector(".exercise")
if (exercise) walkthrough(exercise)
