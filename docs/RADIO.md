# Radio

The lines on the company net are in [Art/radio_script.tsv](../Art/radio_script.tsv), the names of units, places, bearings, distances and numbers in [Art/radio_words.tsv](../Art/radio_words.tsv), and the men in [Art/radio_cast.tsv](../Art/radio_cast.tsv). `Art/voices.py` turns them into recordings and one list per army, `Assets/Resources/Field/Voices/<Army>/Lines.txt`. The game reads that list for radio traffic.

This page says how the voices are recorded, how the lines join into a transmission, how each army speaks, and which real sources the wording rests on.

One row of the script is one line: `key` (what has happened), `army` (US, RU, CN, or FT for the Rebels), `variant`, `state` (how the man is doing), `marks` (`untidy`: said badly on purpose; `we`: he speaks for the men around him too, so the last man standing doesn't use it; `squad`: an assault or a drill for a whole squad, which a team of two or three borrowing his voice never says; `drives`: rolling, parking and calling to the driver, which a helicopter's crew never says; `holds`: the hull has held, true as well when nothing came through), `men` (who records it), `parts` (what he says), `reading` (a + before each stressed Russian vowel, pinyin for Chinese characters with two readings), `english` (the caption, with the same breaks, empty when it equals `parts`), `acting`, `source` (a number from [Sources](#sources) or `own`, for the Rebels the man's country) and `spoken` (Rebels only, the text for the voice model). New lines go after the last variant of a key, so recorded takes keep their numbers.

## Nearby voices

[The short conversations](../Art/banter.tsv) use the fictional radio cast. Each army has 83 scenes. The US and Free Towns speak English with different performances and wording. Frontier speaks Russian and China speaks Mandarin. The two caption columns translate their lines into English. A blank language cell means the exchange belongs to another army.

Record the conversation together so the reply follows the other man’s timing. When a voice carries across a change of speaker, replace the affected turn and check the exchange again. Each actor has a quiet reference at a common level. Check the words and each man's voice separately, and keep the breaths and hesitations around the replies. The pauses in the script are performance directions. A quick reply can overlap by a little as the mixer varies the entry by up to 160 ms either way, informed by [Stivers et al. (2009)](https://doi.org/10.1073/pnas.0903616106) and [Levinson and Torreira (2015)](https://doi.org/10.3389/fpsyg.2015.00731).

Each scene ships as one 24 kHz mono Ogg. The tab-separated rows of `Field/Banter/<army>/Words.txt` give the clip name, occasion, start in milliseconds, actor and English caption. A is the primary soldier, B the other soldier, driver, medic or crew member, C an optional third man. The next start ends the previous turn. Each voice follows its own position, head direction and intervening walls. A caption starts on playback. The mixer keeps the samples for the current exchange outside its permanent sound cache.

Full chatter lets the player overhear friendly soldiers close to the camera. The picture and friendly reports supply the occasion. A new order, danger or the radio can cut a conversation short. For two minutes after a death, the squad and friendly squads that saw it within voice range can only check on each other, help with water under cover or talk quietly during treatment. The same rule cuts off a joke already in progress. The first word spends an exchange for this battle and the next three in the same session. Only a completed exchange can prompt a callback between the same two men, or bring the 75 to 135 seconds of silence before the next ordinary one. Moments that pass sooner (boarding, stepping off, unloading, a delivery, a tank going by) wait 8 to 12 seconds. `Radio.VoiceReach` sets how far off the player overhears a man, 17.3 m at the game's scale. Nothing in this system writes to the match or the radio log.

The men raise their voices in steady noise using [Rindel (2010), equation 1](https://odeon.dk/pdf/A21-ApplAc%202010%20Rindel.pdf#page=3). Above a 45 dBA room, each extra decibel of noise adds half a decibel to a 55 dBA conversation at one metre. The game approximates this with the 250–4,000 Hz field at the nearby listener before the listening window. The mapping of 45 dBA to −62 dBFS, the 72 dBA ceiling and the extra room for footsteps are mix choices. They speak when the voice at least equals the noise at the listener, which table 5 of the same paper calls satisfactory. The estimate freezes when the first man speaks.

## Missing lines awaiting a decision

One lookout per army would record two calls. The second is for a confirmed loss of the aircraft, never for losing sight of it.

| Army | Drone overhead! | Drone’s down! | Price for both |
| --- | --- | --- | --- |
| Union | Drone overhead! | Drone’s down! | $0 in model fees |
| Frontier | Дрон над нами! | Дрон сбит! | $0 in model fees |
| Free Towns | Drone! Over us! | Drone’s down! | $0 in model fees |
| China | 头顶有无人机！ | 无人机打下来了！ | $0 in model fees |

Eight takes in the existing self-hosted ZONOS3-Small workflow would add about 24 KB to the player at the average below. The model has no per-line fee. Any extra machine rental and retakes are outside that figure and unquoted. No recording job has been started.

Until then, the lookout uses a complete existing warning in his own army’s voice when the rotor is heard. The log identifies the drone. There is no spoken claim of a kill.

### Fallujah radio moments

Five events had a signal alone on a clear channel. Giving each a spoken meaning takes **10 takes per army** at minimum with the two existing storm variants. That is 20 for Union and Free Towns, or 40 across all four armies. These are proposed English meanings, pending approval. The drone lines above are separate.

| Event | Words to record | Takes per army |
| --- | --- | ---: |
| Helicopter heard | “I hear rotors!” Sound alone cannot identify the model. | 1 |
| Storm approaching | Both scripted `DustWall` warnings from the west | 2 |
| Town lost | “We’ve lost [town].” Once each for West Bank, Old Bridge, Market Street, New Bridge and East Bank | 5 |
| Attack order intercepted | “Intercept. They’re moving on a town.” The map names the target. | 1 |
| Convoy hit | “Convoy under fire!” | 1 |

Captures can already use a thank-you to the squad on the flag. Naming the same five towns on capture even without a squad to thank would add five `TownTaken` takes per army, bringing the combined list to **30 takes for the two tested armies or 60 for all four**. No recording job has been started.

## Recording

The men are invented. ZONOS3-Small (Apache-2.0) designed each from a written description, and none is a recording or an imitation of a real person.

- **One breath, one recording.** A line is performed whole, with its direction, distance or place in it. Only unit names are separate, because every team answers to one. `SquadVoices.cs` offers a line only if its man has recorded all of it.
- **One man, one quiet clip.** Every take starts from the same calm recording of the man (`Art/radio_cast/<clip>.flac`), and the fear comes from the acting note. From a shouted clip the voice climbs an octave and turns into somebody else.
- **One radio.** A recording is stored plain. `RadioSet.cs` alone makes it a radio: microphone, compression, bandwidth, noise, squelch and the weak signal. `Tools/OnAir.cs` runs the same file outside Unity. How strong the signal is follows from where the caller stands ([law](FORMULAS.md#laws-in-use)): distance, a hill on the way or the walls of a house make him thin, a radio station nearby brings him back, a field telephone is as clear as the command post itself, and a jammer leaves the poorest link.
- **Small on purpose.** No set lets anything above 3.5 kHz through, so a recording ends at 4.2 kHz. That is about 3 KB each in the game, and 8 in the repository, where every OGG file brings its own header. After the radio Whisper gets the same words from it as from the full take. The game loads only what the man on the net is saying.
- **Spoken again, never repaired.** `voices.py bank` listens to each take through that radio on a good, an ordinary and a bad link, and keeps the best one whose words arrive and whose voice is still the man's (a shout shorter than 1.4 s tells less about that, so less is asked of it). That one is then heard once more on the bad link with nothing around it: a listener who has just heard the same line said clearly also gets it when it is mumbled, and a player hasn't. Nobody says only a name, a bearing or a distance, so those are heard beside the clearest thing the man says on a quiet day. Without the bearing, the distance or the number a take has lost its news and counts half at most. What fails is listed for another take. A Russian word stressed on the wrong syllable, or a Chinese character given another of its readings, looks right in any transcript. So a phoneme recogniser writes down the sounds, and a take that fits another reading better than the marked one is spoken again.
- **Nobody goes silent.** Until China has its own recordings, it speaks with `Field/Voices/Interim`, the English ones every army shared before. `RadioChecks` has every kind of team in every army make every report it can, with all its men and with one left, and names each line nobody has recorded.
- **As many as a match needs.** 48 recorded matches were counted per player. Where somebody heard one recording more than three times, the man got one more. A player hears about 440 recordings in 38 minutes, 338 of them different, and one that returns does so after eleven minutes.

```
python3 Art/voices.py jobs jobs.jsonl --army US --takes 1 --done takes
python3 Art/voices.py perform jobs.jsonl
python3 Art/voices.py bank takes --ears <Whisper turbo> --prints <WeSpeaker .onnx> --phones <wav2vec2-xlsr-53-espeak-cv-ft> --radio "dotnet exec OnAir.dll"
python3 Art/voices.py list
```

`perform` needs a ZONOS3-Small server, such as audio.cpp's. It skips a take it already has and speaks it again when the words changed. Give `jobs` more `--takes` to go on with what is missing, and `--log` with the calls of recorded matches to have the ones players hear most done first. `bank --men US/SquadA` does only that man, so several can run side by side. To give a role another voice, change its `clip` in the cast, delete that man's folder and start again.

### How shaken he sounds

Every take gets a number, and among those a listener understands `bank` keeps the one nearest to what the moment asks for. One step is one semitone above the man's ordinary voice, the middle of all his routine calls.

| Step | State in the script | Measured in |
|---|---|---|
| 0 | `calm`, `relief`, `tired`, `grief`, `command` | his own routine calls |
| 1 | `command_urgent`, `moving`, `driving` | military pilots under a heavy workload: +7 Hz and +1 dB [V1] |
| 1.7 | `running` | men reading out of breath after a run: 120 to 133 Hz [V2] |
| 4.3 | `contact` | a pilot when the first engine failed: 117 to 150 Hz [V3] |
| 7.7 | `pinned`, `hit` | middle of seven published emergencies [V3] |
| 10 | `desperate` | the last minutes before a crash: 149 to 264 Hz [V3] |

A raised voice counts as well, because in people a decibel goes with half a semitone [V4]. All recordings are stored at one level, so the loudness is read from the tone: with each decibel a voice is raised, 1 to 4 kHz gains .51 dB on 200 to 800 Hz [V5]. Pitch and loudness are each held against the step, because a voice that is much too high and much too quiet is not a frightened man on average. No moment asks for more than 10 dB over his own voice: open shouting sounds acted, so the rest has to come from pitch, breath and words that break off.

A shout is played in two ways, half the takes told to shout and half told how afraid they are. In a test with four men the first way suited two of them, the second one, and the fourth did as well with both.

Two things in this are judged by ear and not measured: which state belongs to which step, and that pitch and loudness count the same. The number never overrules a listener. A take that sounds made up is spoken again, whatever it scores.

## Putting a transmission together

An army has eleven to thirteen men on the net: three to five squad leaders, two gunners, two drivers, and one each for the medics, the tanks, the other vehicles and headquarters. A team keeps its man for the whole match, and with more teams than men one man answers for several. For 20 seconds he is taken for the team he last spoke for, so another of his teams leaves out its small talk and gives its name with real news.

A `|` marks where a breath may join two bursts. Every burst is complete on its own. A transmission has at most three, the name included. `{unit}` always stands alone, so one recorded name serves every line. It is the speaker in `Name`, the team being called in command lines and the missing team in `Gone` and `Lost`. The name is said in the mood of the words around it. A team leaves its name out when the net heard it within two minutes, because the caption shows it. Headquarters always says whom it means, and takes the recording of that name that has rested longest.

- **Calm or moving:** name, news, then where. "Squad Three. Enemy infantry. North, two hundred meters."
- **Contact, pinned, hit or desperate:** the news first, alone or said twice. The name comes once after it, or not at all while the same team is still talking. Drop the distance or send it as a later burst. Blind listeners heard "name, status, bearing, number" at one pace as a game.
- **Which news first:** the worst. `Incoming`, `Gone`, `VehicleBurning`, `Swarmed`, `LastMan`, `LastMen`, `Losses`, `VehicleHit`, `VehicleContact` as the enemy opens fire on the hull, `Surrounded`, `Wounded`, `ManDown`, `Flanked`, `Pinned`, `KilledMore`, `Killed`, `TakingFire`, `TakingFireUnknown`, `Contact…`, `AmmoOut`, `AmmoLow`. Everything down to `Surrounded` cuts in on a call for a medic and takes its caption off the screen. So does Command when somebody saw enemy armour knocked out.
- **Where:** `Where` or `WhereClose` after `Contact…`. `From` after a burst that has no `{dir}` of its own.
- **Need:** `NeedMedic` after casualties, `NeedSmoke` or `NeedFire` after `Pinned` and `Flanked`, `NeedHelp` after `Surrounded`, `Swarmed`, `Losses`, `LastMen` and `LastMan`.
- **Where to:** an answer to an order names the place only when the order ends inside a town.
- **At once:** the click sounds the moment an order from the player's own hand goes out. The voice waits until a unit has the order, then says what is so, on a busy net too: the first of the selection that has it, and the first that can't do it, cutting in on a routine report. Never in the words of the answer before.
- **New armour:** a tank or other armoured vehicle nobody has told of, or that nobody saw for thirty seconds, is called at once, in the middle of a fight with others too, and cuts in like a hit. So does the first fire at a place nobody has spoken of for twelve seconds, on everything milder than a casualty. Both rather repeat a wording than stay unsaid.
- **Once:** a crew that has called an enemy vehicle doesn't call the same one again when it opens fire within those thirty seconds. The bearing is where that vehicle is known to be as the man starts to speak (`RadioCall.AtPlayback`). Every bearing is said once per line. Fire reported in the same breath as a contact is "taking fire", never a bare second bearing.
- **A shell or rocket at a vehicle:** the crew calls out how it ended the moment it lands, not with the next roll call. Through: `VehicleHit` or `VehicleBurning`. Stopped, glanced off or a dud: only the wordings of `VehicleHit` marked `holds`. Past within 3 m (`Laws.PassRadius`): `TakingFire`. The hit that finishes the vehicle is called too, by whoever is getting out, wounded or not (`Person.LeavingHull`): only wordings of `VehicleHit` without `holds`. After it that crew is off the air. All of them cut in and rather repeat a wording than stay unsaid. The roll call says nothing about damage already called (`RadioNet.Struck`).
- **Own trips:** a supply run, a call for help or the way back is nobody's order, so nobody answers it or reports arriving. The unit speaks when it has news.
- **Only what is so:** "in position" needs everyone who is up inside the house or at the trench the order named, and nobody says it on the way to a vehicle. A squad with nobody up never calls "all quiet".
- **Who was lost:** few men recorded the names of other branches. When the witness can't name the lost unit, headquarters names it first and he speaks after it, so "they're all dead" can't be taken for the enemy. With no witness near, headquarters alone misses them. Nobody mourns a crew that got out alive.
- **Pace:** after a long transmission use a short one, a question or an untidy line.

When the battle is decided the net falls silent, even in the middle of a word. After 1.2 seconds headquarters says once how it ended (`BattleWon` or `BattleLost`), and nobody speaks after that.

Start a sentence with a capital when a slot opens it.

### Untidy lines

Lines marked `untidy` are said badly on purpose: false starts, a corrected word, a word lost to breath, half a sentence to the man beside him. A transmission has one at most, and it opens with it. A hyphen after a fragment ("tak- taking") is a word cut off. Chinese uses …… instead. Three dots are a gap with only breath in it. Captions leave out broken words and fillers.

### Questions and answers

| After | Command asks | The team answers |
|---|---|---|
| `TakingFireUnknown` | `AskWhere` | `AnswerWhere` once a side is known, otherwise `AnswerNoIdea` |
| `Pinned`, `Flanked` | `AskMove` | `AnswerCant`, or `FallBack` when it really goes |
| `ManDown` | `AskHurt` | `AnswerHurt` |
| `SelfHit`, the last man of a team hit himself | `AskSelf` | `AnswerSelf` |
| A call that was talked over or broke up | `AskAgain` | `AgainManDown`, `AgainPinned`, `AgainFire`, `AgainArmour` or `AgainContact`, whichever was lost |

- Questions without `{unit}` need the asked team to be the last one heard.
- `AnswerWhere` closer than 25 m needs a line without a distance, so every man on foot records one.
- `AgainFire` holds with or without a known side, `AgainArmour` for a tank and an armoured vehicle, `AgainContact` for any enemy.
- `AskHurt`, `AnswerHurt` and `AgainManDown` are about exactly one wounded man who is alive. No line promises he will live.
- `SelfHit` and `AnswerSelf` say I. The call for a medic is part of `SelfHit`, because nobody is left to ask for one. He may say that he is cold or that it hurts, never what the wound is.

### What a line may claim

- `Contact…`: the team sees it. No line says how many, that it moves, or that it has seen us. `ContactArmour` is any armed vehicle that is not a tank. Take `calm` rows for a far contact, `contact` rows for a near one. `WhereClose` is under 25 m.
- `VehicleContact` is for a crew with a gun and a sight.
- Whoever drives a truck, an excavator or an ambulance is a driver. He parks, waits and goes. He has no driver to order about, no gun and no sight, so he never says "Driver, move out", scans, names a target or asks for ammunition. The excavator has one man in it, who says I.
- A team of two or three borrows a squad leader's voice, so the lines for a whole squad are marked `squad`: taking a building, manning a trench, digging in. A medic doesn't ask for a medic.
- `TakingFire` needs a known direction, otherwise use `TakingFireUnknown`. A squad that sees nobody still knows the side it is shot at from, so it asks only when nobody in it does. No line names the weapon, because the call covers a rifle and a tank gun alike. Variant 3 tells people to get down, so it is for people on foot.
- `ManDown` is one wounded, `Wounded` has a `{count}` of two or more (recorded up to six; for seven or eight he says `Losses`, `LastMen` or `LastMan`), `Killed` is one dead, `KilledMore` any number, `Losses` half the team, `LastMen` two left, who say we. `LastMan` is the only one left and says I.
- `VehicleHit` still works. `VehicleBurning` is down to a third of its hull and says smoke, never fire.
- `Flanked` is an enemy on one side besides the front. No line says he is behind the team. `Surrounded` is all round.
- `Incoming` is spoken while the shells are in the air. No line says one has landed.
- `Gone` is a neighbour within 120 m whose team no longer exists. He may say they are dead or that nobody answers, never how it happened.
- `TownContested` is a town we still hold with the enemy in it. No line says it is lost or that he only comes near.
- `AmmoOut` holds for nearly empty and empty. `Quiet` says the firing stopped, never that the enemy left.
- `Near` never promises to come. No command line promises help.
- `DustWall` goes to everyone when the wall is first seen. The men say west and one minute, so record it again if `Battlefield.Breeze` or `Weather.Warning` changes. Nobody has recorded it yet, so the net stays silent. `RadioChecks.Desk` and `ToAll` get it with the recordings.
- `WarnTank` and `WarnArmour` go to everyone after one team's report, with the place nearest to what it saw. `GroupPinned` and `GroupLost` need two teams of one fight. `Joint…` needs the neighbour's own report.
- `Check`, then `CheckAgain`, then `Lost`, with silence between them.

Headquarters is calm and formal. Use `command_urgent` only while a team in that fight is pinned, hit or worse, and go back to `command` after `Quiet`. It may stay calm in the middle of that too.

## Names, numbers and distances

The caption keeps the name on the map. The voice says it the way that army would: Medic 02 is "Medic Two", «Медик-два» or 卫生二组. The Russian map says T-90M and the crew says «Девяностый». A name never changes its ending. What follows a preposition does, so `radio_words.tsv` has each place in the cases the lines ask for, as in `{place:at}`.

- **U.S. numbers:** one to nine as usual. From ten up, digit by digit: Squad One-Zero, Squad One-Two.
- **Chinese numbers:** 一 to 十二 as ordinals, and never 两. The famous 洞幺两三四五六拐八勾 is for numbers read digit by digit, which these names are not.
- **Distances:** in steps of fifty metres, and the caption shows what he says. Always say метров after двести: on its own it means a dead man, as триста means a wounded one.
- **Command posts:** *Cobalt Six* (teams call it *Cobalt*), *Маяк* (Ма+як), *昆仑* (Kunlun), and *Teacher* for the Rebels.
- **Vehicles** go by what that army calls them: Cat, Хитачи, Девяностый, Бэха. A captured one keeps its map name. A captured excavator is just the excavator, and a Chinese crew puts 缴获 (captured) in front.

## The Rebels

Four neighbours hold the town together, and the `source` column says who speaks: GE a Georgian, RS a Serb, TR a Turk, DE a German volunteer. Each keeps to his own lines, and each team keeps its man for the whole match. The command post, *Teacher*, is an older Serbian schoolmaster, and every command row is his. He is calm and exact, and only his grammar is foreign.

The accent is in the words, so it survives the radio:

- **Georgian:** no "it" or "there" ("Is tank there!"), "no" before the verb ("We no move"), words said twice.
- **Serb:** "on" for "at" and "to" ("They shoot on us"), double negatives ("Nobody can't move"), his own word order ("Hit we are").
- **Turk:** -ing without "is" or "are" ("They shooting to us"), "there is" at the end ("Soldier there is"), a singular where English has a plural ("Bullet is few").
- **German:** his own word order ("We come not forward"), "or?" at the end, and false friends ("We become fire" for getting it). He warns of shells and tanks with "Achtung!".

Nobody says "please". In fear one word of his own language slips out, never more than one burst of it in a transmission. The caption gives plain English.

| Man | His words |
|---|---|
| GE | aba right then, bichebo boys, chqara quick, dzmao brother, ghmerto God, kargi good, ki yes, mishvelet help, modian they're coming, vaime oh no |
| RS | ajde come on, beži run, bože God, brate brother, brzo quick, čoveče man!, dobro good, dole down, eno there it is, gotovo it's over, hvala thank you, lezi lie down, ljudi people, majko oh mother, ne no, nema none, pazi look out, polako slowly, svima to all, šanse a chance, upomoć help |
| TR | abi brother, anam oh mother, bak look, çabuk quick, dur stop, eyvah oh no, hadi come on, hayır no, imdat help, kardeşim my brother, koş run, tamam okay, yat lie down, yavaş slowly, yok none |
| DE | Achtung, ja yes, los go, Mensch oh man, schnell quick |

`spoken` is the same line spelled the way his own language would write what he says, because the voice model keeps the accent only then. The German's is plain English. `radio_words.tsv` has the names, bearings and distances in the same spelling.

## Mandarin on a narrow radio

A narrow radio blurs the tune that tells one syllable from another, so the lines lean on longer words: 赶快 for 快, 全都 for 都, 不要 for 别, 受伤 for 伤了, 撤退 for 撤, 炮击 for 炮. Words that only the tone separates are gone: 哪儿 and 那儿, 哪边 and 那边. Commas, ！ and …… are real gaps, so keep them in the recording. Two traps remain. 弃车 (abandon the vehicle) sounds like 汽车 (car), so it always comes with 下车. 一 and 七 differ by one hissed consonant, so check 一班 against 七班 in the listening test.

Never use 那个 as a filler. Said fast it is *nèige*, which an English-speaking player hears as a slur. The fillers here are 嗯 and 这个.

## Real voice procedure

Numbers in brackets point to [Sources](#sources). *Own* marks what rests on my knowledge alone.

### United States

- **Opening and closing:** "A1D, this is B6T, over", answered "B6T, this is A1D, over". The first call may be skipped when reception is good. Roger means received, wilco means understood and will comply, so nobody says both. Nor "over" with "out" [US1]. In the game the name alone opens a call and the released key closes it (*own*).
- **Names:** a word for the unit, then a number or colour. Platoons are Red, White and Blue, tanks add their hull number [US4]. The commander is Six [US13].
- **Numbers:** digit by digit, exact thousands as one word [US1]. Clear conditions allow normal numbers, and exact hundreds are spoken as such in target reports [US2].
- **Contact:** alert, location, target, then how to engage. Direction by compass point is one of the taught ways, and targets have fixed words: tank, PC, truck, troops [US3]. Report an enemy the platoon has not seen, and do not inflate it [US5].
- **Casualties:** return fire first, stop the bleeding, press, dress, tourniquet [US12]. A pilot at Wanat: "I have a total of nine KIA" [US9].
- **Fire:** "Z57, this is 271, adjust fire, over", the grid next, each part read back [US6]. "Immediate smoke" covers men under fire. The mortars fire when ready unless told "at my command" [US7].
- **Under fire:** leaders use these elements "without adhering to a strict format" [US3]. From COP Keating: "We've got people inside our wire!!!" and "I have too many wounded" [US10]. A Medal of Honor soldier remembers "like a general direction, like east" [US11].
- **Crews:** a tank under anti-tank fire shoots back first and reports second, and platoon messages "must be short and informative" [US4]. Talk inside the hull names the man first: gunner, driver (*own*).

### Russia

- **Opening and closing:** «Альфа, я Бета, приём», answered «Я Альфа, приём». No answer in a minute, call again, up to three times. In bad noise the name is doubled. Speak in a full voice but never shout, because shouting distorts [RU1].
- **Names:** a word and a two-digit index, taken from families such as trees, birds or animals [RU1]. Heard in March 2022: «"Мангуст", "Мангуст", я "Барсук"», «Вулкан 27» [RU3]. We use role words, because the map shows roles.
- **Contact:** the place first, then the target, then what marks the spot, distances in metres. The answer is «Цель вижу» or «Цели не вижу» [RU2].
- **Acknowledging:** «Я понял» [RU4], «принял», «плюс» for yes, «плюс-плюс» for understood, «минус» for refused [RU5].
- **Casualties:** «триста!» means I have a wounded man or I am wounded, «двухсотый» is dead [RU5, RU6]. The figures come from cargo codes [RU7].
- **Fire:** «отработать» is to hit a target [RU7], «по нам работают» is we are being shelled [RU5], «прилёт» is a shell landing here [RU6].
- **Under fire:** intercepts keep the names and drop the rest: «"Иртыш", я "Амур", устраняю проблему, стрелять не могу!» [RU3]. A driver says the important half twice: «На шоссе обстрел артиллерии. На шоссе обстрел артиллерии» [RU4].
- **Crews:** single words. «Огонь» allows the shot, the man firing reports «Выстрел», and he calls «Короткая» or «Стой» to the driver for a short or a full halt. Every soldier reports when half and then three quarters of his ammunition is gone [RU2].

### China

- **Opening:** “洞幺、洞幺，拐两呼叫！”, answered “洞幺听到，拐两请讲！” [CN1]. Also “洞幺洞幺，我是洞拐” and “洞幺收到，洞拐请讲” [CN2].
- **Numbers:** 0 to 9 are 洞幺两三四五六拐八勾, because dialects confuse the everyday words [CN2].
- **Contact:** who should listen, the direction, the enemy, the order: “全车注意，右前方发现‘敌’坦克，歼灭！” [CN5]. With distance: “你连右前方500米处” [CN4]. Infantry squads use the same frame with 全班注意 [CN6], and so do warnings to several vehicles: 各车警戒 [CN9].
- **Acknowledging:** “收到！” [CN5]. 明白 and 是 are *own*.
- **Orders:** “命你部紧急机动至预定地域” [CN12], “下车战斗，执行！” [CN13], “各组加强隐蔽” [CN16], “一组前进，二组、三组掩护” [CN15].
- **Casualties:** in an exercise, “刘畅被击倒了，火力组掩护，我去把他救下来！” [CN10], and “巡逻队遭‘敌’火力打击，立即前出救治！” for the medics [CN11].
- **Fire:** “我方阵地暴露，请求转移！”, “呼叫炮兵火力打击！” [CN7], “阵地暴露，立即转移” [CN8].
- **Under fire:** every Chinese source is an exercise. Fear, swearing and broken sentences are *own*.
- **Crews:** “全车注意，冲击执行”, “左前方敌坦克穿甲弹一发，歼灭！” [CN3].

### Rebels

A volunteer's call sign is more often given than chosen: one short, clear word, never the same twice in a group, and similar sounds are avoided. Granddad, Father, Uncle, Black and Quiet were the most popular in Ukraine before 2022 [FT1]. In its foreign legion "the biggest challenge during combat missions" is the language barrier, and translators pass the orders on by radio [FT2]. Everything else about the militia is *own*.

## Sources

- **US1** [ATP 6-02.53](https://publi.cz/download/publication/4880?online=1), Techniques for Tactical Radio Operations, 13 Feb 2020, App. I, pp. I-1 to I-5.
- **US2** [ACP 125(G)](https://web.cs.dal.ca/~jamie/Words/Notes/ACP%20125%20(G)%20Radio%20Telephone%20Procedures%20NOV%202016.pdf), Radio Telephone Procedures, Nov 2016, paras 305–310, 632–633 ("nothing heard").
- **US3** [FM 3-21.8](https://usu.edu/military-science/files/tools-for-cadets/the-infantry-rifle-platoon-and-squad.pdf), The Infantry Rifle Platoon and Squad, 28 Mar 2007, pp. 2-21 to 2-24, Table 2-6.
- **US4** FM 17-15, Tank Platoon, [ch. 2](https://www.globalsecurity.org/military/library/policy/army/fm/17-15/chp2.htm) and [ch. 3](https://www.globalsecurity.org/military/library/policy/army/fm/17-15/chp3.htm).
- **US5** [ATP 3-90.1](https://archive.org/download/atp3_90x1/atp3_90x1.pdf), Armor and Mechanized Infantry Company Team, 27 Jan 2016, paras 6-72 to 6-77. [ATP 3-20.15](https://irp.fas.org/doddir/army/atp3-20-15.pdf), Tank Platoon, paras 4-88, 4-89.
- **US6** [FM 3-21.71](https://www.globalsecurity.org/military/library/policy/army/fm/3-21-71/ch8.htm), ch. 8, figs 8-2 to 8-4.
- **US7** [FM 23-91](https://www.globalsecurity.org/military/library/policy/army/fm/23-91/ch5.htm), Mortar Gunnery, ch. 5, paras 5-1 to 5-8.
- **US8** [Cadet battalion TACSOP](https://www.shu.edu/documents/Pirate-BN-ROTC-Tactical-Standing-Operating-Procedures.pdf): green, amber and black for ammunition.
- **US9** [Wanat: Combat Action in Afghanistan, 2008](https://www.govinfo.gov/content/pkg/GOVPUB-D110-PURL-gpo2790/pdf/GOVPUB-D110-PURL-gpo2790.pdf), Combat Studies Institute, pp. 159–166.
- **US10** Thomas Ricks, [The battle of COP Keating](https://foreignpolicy.com/2009/10/10/the-battle-of-cop-keating-an-earwitness-account/), Foreign Policy, 10 Oct 2009.
- **US11** [Kyle White, Army press transcript](https://api.army.mil/e2/c/downloads/341640.pdf), 23 Apr 2014.
- **US12** [Cadet handbook](https://usu.edu/military-science/files/tools-for-cadets/cadet-handbook.pdf), tasks 081-COM-1001 and 1032. "High and tight" from [combat casualty care guidelines](https://health.mil/Reference-Center/Publications/2015/04/29/Tactical-Combat-Casualty-Care-Guidelines), which I saw only in a search summary.
- **US13** [Commanding general explains meaning of Gold Eagle 6](https://www.army.mil/article/90029/commanding_general_explains_meaning_of_gold_eagle_6), army.mil, 25 Oct 2012. FT1 gives "Checkmate 6" for a company commander.
- **RU1** [Дудак, Федоренко, Горовенко](https://libeldoc.bsuir.by/bitstream/123456789/40729/1/Dudak_2020.pdf), BSUIR (Belarus), 2020, §1.4.1–1.4.4, pp. 26–31, and pp. 105–107 for call sign words.
- **RU2** [Самарский ГТУ, Огневая подготовка, раздел 8](https://military.samgtu.ru/uploads/study_guides/ognevaya/razdel_8.doc): target indication, commands, ammunition reports.
- **RU3** [Настоящее Время (RFE/RL)](https://www.currenttime.tv/a/voennye-rf-perehvat-razgovorov-pod-kievom-nachalo-voyny/33714267.html): intercepted Russian radio, March 2022.
- **RU4** [Медиазона](https://zona.media/article/2022/04/28/ai_war), 28 Apr 2022: intercepted Russian radio.
- **RU5** [Словарь войны 2022–2025](https://praguesupport.com/wp-content/uploads/2025/03/slovar-vojny-2022_2025.pdf), Prague Support Team. It covers both sides and marks words used by one.
- **RU6** [Российская газета](https://rg.ru/2026/04/14/s-nachala-svo-voennaia-leksika-ukrepilas-v-russkom-iazyke.html), 14 Apr 2026.
- **RU7** [NEWS.ru](https://news.ru/society/peredok-i-mobiki-chto-znachat-armejskie-terminy-populyarnye-u-rossiyan/), 9 Oct 2023.
- **CN1** [“军语”里的那些秘密](http://www.xinhuanet.com/mil/2016-03/21/c_128818839.htm), 中国军网-人民武警, 21 Mar 2016.
- **CN2** [部队中为什么将0念“洞”](https://m.gmw.cn/2025-09/19/content_1304154111.htm), 中国新闻网, 19 Sep 2025.
- **CN3** [CCTV-7 军武零距离](https://www.peopleapp.com/column/30049043012-500006254174), 12 May 2025: tank simulator and live fire.
- **CN4** [81.cn 10051327](http://www.81.cn/yw_208727/10051327.html), artillery. **CN5** [16348459](http://www.81.cn/yw_208727/16348459.html), tank crews. **CN6** [环球网](https://hqtime.huanqiu.com/article/4Ce89Q2jwMm), mechanised infantry squad.
- **CN7** [mod.gov.cn 16377007](http://www.mod.gov.cn/gfbw/wzll/lj/16377007.html), calling the artillery. **CN8** [81.cn 16492232](http://www.81.cn/lj_208555/16492232.html), moving guns under fire. **CN9** [16478629](http://www.81.cn/zt/2026nzt/dlcxsmfjqjzcqzzgrmjfjjj99zn/chljzjb/16478629.html), fighting vehicles at night.
- **CN10** [81.cn 10102487](http://www.81.cn/lq_208565/jdt_208566/10102487.html), casualty in a street drill, 26 Oct 2021. **CN11** [16462042](http://www.81.cn/lj_208555/16462042.html), medics.
- **CN12** [解放军报](https://cssn.cn/jsx/jsx_jqlw/202511/t20251114_5949295.shtml), 14 Nov 2025. **CN13** [人民日报](https://paper.people.com.cn/rmrbwap/html/2024-01/31/nw.D110000renmrb_20240131_1-10.htm), 31 Jan 2024, p. 10.
- **CN14** [81.cn 10126641](http://www.81.cn/2022zt/2022-01/22/content_10126641.htm): “前方发现小股‘敌人’！”. **CN15** [10047070](http://www.81.cn/hjj_208561/jdt_208562/10047070.html), 10 Jun 2021. **CN16** [mod.gov.cn 4898877](http://www.mod.gov.cn/gfbw/wzll/yw_214068/4898877.html).
- **V1** Huttunen, Keränen, Väyrynen, Pääkkönen and Leino, [Effect of cognitive load on speech prosody in aviation: evidence from military simulator flights](https://pubmed.ncbi.nlm.nih.gov/20832770), Applied Ergonomics 42, 2011.
- **V2** Trouvain and Truong, [Prosodic characteristics of read speech before and after treadmill running](https://www.isca-archive.org/interspeech_2015/trouvain15_interspeech.pdf), Interspeech 2015, Table 2.
- **V3** Van Puyvelde, Neyt, McGlone and Pattyn, [Voice stress analysis: a new framework for voice and effort in human performance](https://www.frontiersin.org/articles/10.3389/fpsyg.2018.01994/full), Frontiers in Psychology 9, 2018, Table 5. Ruiz 1996 and Brenner 1985 are two of the cases in it.
- **V4** Gramming, Sundberg, Ternström, Leanderson and Perkins, Relationship between changes in voice pitch and loudness, Journal of Voice 2, 1988, as quoted by [Alku, Vintturi and Vilkman](https://www.isca-archive.org/eurospeech_2001/alku01_eurospeech.pdf), Eurospeech 2001.
- **V5** ANSI S3.5-1997, speech spectra for normal, raised, loud and shouted voices, as listed in the [SII package](https://cran.r-project.org/package=SII).
- **FT1** Yurii Marchenko, [How call signs are given](https://united24media.com/war-in-ukraine/how-do-you-end-up-being-called-kitten-in-the-ukrainian-army-18049), United24 Media.
- **FT2** [The 2nd International Legion](https://ukrainianweek.com/2nd-international-legion-ukraine/), The Ukrainian Week.

## To confirm with a native speaker

**U.S.**
- "Black on ammo!", "Amber on ammo": shouted by a squad, or only written in reports?
- "Effective fire, north!", "Peel back! Go!", "Last calling station": right for a company net?
- "Mortar Track One" for the M1064A3. "He's hit pretty good" may read as praise.

**Russia** (two independent readings by language models so far, no native speaker)
- «Плюс» and «Минус» to a commander: both readers find them right for today.
- «Стрелок-два», «Девяностый-один», «Птур-четыре»: два, второй or ноль-два?
- «Он двести», «Триста!» about one's own friend: colder than intended?
- «Пакетом кроют!» only fits rocket launchers, so it is not used for mortars.
- The marked stress of every word. `voices.py bank` holds the recordings to it.
- «Всё, мужики. Победили.» from a command post after a battle won: too familiar?

**China** (two independent readings by language models so far, no native speaker)
- 听到请回答 is preferred to 收到请回答.
- Listen for 迫击炮 (pǎi), 车载炮 (zài) and 一班 against 七班.
- 妈的 is real swearing. Mild enough for the rating?
- 盐市口, 砖窑, 南工厂 and 编组站 as place names. 战壕 or 堑壕 on the radio.
- “任务完成。辛苦了。” after a battle won and “都撤下来吧。” after a lost one, from a command post.

**Rebels**
- A Georgian, a Serb, a Turk and a German each for the `spoken` spelling and for whether the broken English stays dignified: "Road yok!", "Hit we are, but we are here!", "Is tank there!".
- *Vaime*, *eyvah* and *bože* as a man under fire says them, and *abi* to a stranger of the same age.
