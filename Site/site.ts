const menuButton = document.querySelector<HTMLButtonElement>("#toggle")!
const header = document.querySelector("header")!
function menu(open: boolean) {
  menuButton.setAttribute("aria-expanded", String(open))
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
const sample = document.querySelector<HTMLMediaElement>("main audio, dialog video")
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
  const video = dialog.querySelector("video")
  const videoError = () => {
    if (!video) return
    video.hidden = true
    dialog.querySelector<HTMLElement>(".fallback")!.hidden = false
  }
  video?.addEventListener("error", videoError)
  function playFilm(player: HTMLVideoElement) {
    if (player.error) player.load()
    player.hidden = false
    dialog!.querySelector<HTMLElement>(".fallback")!.hidden = true
    player.play().catch(error => {
      if (error.name === "NotSupportedError" && player.error) videoError()
    })
  }
  const films = dialog.querySelectorAll<HTMLButtonElement>("[data-film]")
  for (const button of films) {
    button.addEventListener("click", () => {
      if (!video) return
      if (button.getAttribute("aria-pressed") !== "true") {
        for (const film of films) film.setAttribute("aria-pressed", String(film === button))
        video.poster = button.dataset.poster!
        video.setAttribute("aria-label", button.textContent!)
        dialog.querySelector("#film")!.textContent = button.dataset.description!
        video.querySelector("track")!.src = button.dataset.captions!
        video.src = button.dataset.film!
      }
      playFilm(video)
    })
  }
  document.querySelector(".zoom, #watch")!.addEventListener("click", () => {
    dialog.showModal()
    if (!video) {
      const detail = dialog.querySelector(".detail")!
      detail.scrollLeft = (detail.scrollWidth - detail.clientWidth) / 2
      return
    }
    playFilm(video)
  })
  dialog.querySelector(".close")!.addEventListener("click", () => dialog.close())
  dialog.addEventListener("click", event => {
    if (event.target === dialog) dialog.close()
  })
  dialog.addEventListener("close", () => {
    if (video) {
      video.pause()
      video.currentTime = 0
    }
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

const viewer = document.querySelector(".viewer")
if (viewer) {
  const buttons = [...viewer.querySelectorAll<HTMLButtonElement>("[data-view]")]
  const locations = document.querySelectorAll<HTMLElement>(".location")
  const scenes = document.querySelectorAll(".scene")
  const particles = document.querySelector(".weather")!
  let selected = 0
  let requested = 0

  const show = async (index: number) => {
    requested = (index + scenes.length) % scenes.length
    const target = requested
    const image = scenes[target].querySelector("img")!
    if (target === selected) {
      viewer.removeAttribute("aria-busy")
      return
    }
    viewer.setAttribute("aria-busy", "true")
    if (image.complete && !image.naturalWidth) image.srcset = image.srcset
    try {
      await image.decode()
    } catch {
      if (target !== requested) return
      viewer.removeAttribute("aria-busy")
      requested = selected
      notify("District artwork couldn’t load. Try another district.")
      return
    }
    if (target !== requested) return
    viewer.removeAttribute("aria-busy")
    statusBox.textContent = ""
    selected = target
    const thumbnail = buttons[selected].querySelector("img")!
    if (thumbnail.hidden) thumbnail.src = image.currentSrc
    buttons.forEach((button,i) => {
      const current = selected === i
      scenes[i].classList.toggle("current", current)
      button.setAttribute("aria-pressed", String(current))
      locations[i].hidden = !current
    })
    particles.classList.toggle("snow", ["basin","frostmill"].includes(buttons[selected].dataset.view!))
  }

  buttons.forEach((button, i) => {
    const thumbnail = button.querySelector("img")!
    thumbnail.hidden = thumbnail.complete && !thumbnail.naturalWidth
    thumbnail.addEventListener("error", () => { thumbnail.hidden = true })
    thumbnail.addEventListener("load", () => { thumbnail.hidden = false })
    button.addEventListener("click", () => show(i))
  })
  viewer.querySelectorAll<HTMLButtonElement>("[data-step]").forEach(button => {
    button.addEventListener("click", () => show(requested + Number(button.dataset.step)))
  })
  const hero = document.querySelector(".hero")!
  new IntersectionObserver(([entry]) => {
    hero.classList.toggle("away", !entry.isIntersecting)
  }).observe(hero)
  document.addEventListener("keydown", event => {
    if (hero.classList.contains("away") || event.target instanceof HTMLInputElement || dialog?.open || event.altKey || event.ctrlKey || event.metaKey) return
    if (event.key === "ArrowRight") show(requested + 1)
    if (event.key === "ArrowLeft") show(requested - 1)
  })
  if (!matchMedia("(prefers-reduced-motion: reduce)").matches) {
    // Same drifting motes as the game menu. Switch to snowfall on winter maps.
    for (let i = 0; i < 62; i++) {
      const mote = document.createElement("i")
      mote.style.cssText = `left:${Math.random()*100}%;top:${Math.random()*100}%;--size:${Math.random()*2.5+1}px;--speed:${Math.random()*6+4}s;--offset:-${Math.random()*10}s`
      particles.append(mote)
    }
  }
}

// A worked example of Town Control with the default Alder Reach deliveries.
function walkthrough(lesson: Element) {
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
    send.textContent = "Send scouts to " + name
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
    const total = first ? 100 : secondTruck ? 280 : 190
    clock.textContent = first ? "00:00" : secondTruck ? "01:00" : "00:15"
    supplies.textContent = String(total - (hasSquad ? 100 : 0) - (hasBunkhouse ? 90 : 0))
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
          : "The bunkhouse adds two unit slots when finished. Four people are still available. You need two more before you can recruit a full squad."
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

for (const group of document.querySelectorAll("#ai [role=group]")) {
  const buttons = group.querySelectorAll<HTMLButtonElement>("button[aria-pressed]")
  for (const button of buttons) {
    button.addEventListener("click", () => {
      for (const option of buttons) {
        const selected = option === button
        option.setAttribute("aria-pressed", String(selected))
        document.getElementById(option.getAttribute("aria-controls")!)!.hidden = !selected
      }
    })
  }
}

const roster = document.querySelector(".cast")
if (roster) {
  const inspecting = document.getElementById("profiles")!
  const names = roster.querySelectorAll<HTMLButtonElement>("[data-name]")
  const switchMode = () => {
    const example = inspecting.hidden === true
    roster.querySelector<HTMLElement>(".profiles")!.hidden = example
    roster.querySelector<HTMLElement>(".volunteers")!.hidden = !example
    const selected = roster.querySelector<HTMLElement>("[data-helper][aria-pressed=true]")!
    for (const name of names) {
      name.disabled = example
      name.classList.toggle("volunteer", example && name.dataset.name === selected.dataset.helper)
    }
  }
  document.querySelector(".toggle-mode")!.addEventListener("click", switchMode)
  roster.querySelector(".views")!.addEventListener("click", switchMode)
}

// Silent game captures run once when in view. Keep explicit pauses across scrolls.
function recording(frame: Element) {
  const movie = frame.querySelector("video")!
  const control = frame.querySelector<HTMLButtonElement>(".playback")!
  const reduced = matchMedia("(prefers-reduced-motion: reduce)")
  let paused = false
  let visible = false
  function update() {
    control.classList.toggle("playing", !movie.paused)
    control.setAttribute("aria-label", movie.error ? "Retry clip" : movie.ended ? "Replay clip" : movie.paused ? "Play clip" : "Pause clip")
  }
  function play() {
    movie.play().catch(update)
  }
  function sync() {
    if (!visible || document.hidden || dialog?.open) movie.pause()
    else if (!paused && !reduced.matches && !movie.ended && !movie.error) play()
  }
  for (const event of ["play", "pause", "ended", "error"]) movie.addEventListener(event, update)
  control.addEventListener("click", () => {
    paused = !movie.paused && !movie.error
    if (paused) movie.pause()
    else {
      if (movie.error) movie.load()
      play()
    }
  })
  reduced.addEventListener("change", () => reduced.matches ? movie.pause() : sync())
  document.addEventListener("visibilitychange", sync)
  dialog?.addEventListener("toggle", sync)
  new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting && entry.intersectionRatio >= .25
    sync()
  }, {threshold: .25}).observe(frame)
}
for (const frame of document.querySelectorAll(".recording")) recording(frame)

const minutes = document.querySelector<HTMLInputElement>("#elapsed")
if (minutes) {
  const time = minutes.closest<HTMLElement>(".memory-panel")!
  const influence = time.querySelector("output")!
  // Staff.Record discounts an outcome over ten minutes. The strip has one frame per minute.
  const showMinute = () => {
    const value = minutes.valueAsNumber
    time.style.setProperty("--minute", String(value))
    influence.value = (100 - value * 10) + "%"
    const when = value === 0 ? "Now" : value + (value === 1 ? " minute later" : " minutes later")
    minutes.setAttribute("aria-valuetext", when + ", " + influence.value + " influence remaining")
  }
  minutes.addEventListener("input", showMinute)
  showMinute()
}

const chapters = document.querySelector<HTMLElement>(".chapters")
if (chapters) {
  const sections = document.querySelectorAll<HTMLElement>("#ai section")
  const links = chapters.querySelectorAll('a[href^="#"]:not([href="#main"])')
  const visible = new Set<Element>()
  const observer = new IntersectionObserver(entries => {
    for (const entry of entries) {
      if (entry.isIntersecting) visible.add(entry.target)
      else visible.delete(entry.target)
    }
    const active = [...sections].find(section => visible.has(section))
    if (!active) return
    for (const link of links) {
      if (link.getAttribute("href") === "#" + active.id) link.setAttribute("aria-current","location")
      else link.removeAttribute("aria-current")
    }
  }, {rootMargin:"-20% 0px -40% 0px"})
  for (const section of sections) observer.observe(section)
}
