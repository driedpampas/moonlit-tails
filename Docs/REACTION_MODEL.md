# Reaction model: characters and events it understands

The customers' short spoken reactions can come from a small fine-tuned model (Gemma 3 1B, "moonlit v3").
The game decides **what happened**; the model only **words it** in that character's voice.
The model, its setup guide and the gateway are in the [model-v3 release](https://github.com/driedpampas/moonlit-tails/releases/tag/model-v3)
and in [`Tools/reaction-gateway`](../Tools/reaction-gateway/README.md).

## The one prompt format

```
<Name> tag
```

- One user message, nothing else: no system prompt, no history.
- `Name` is one of the 10 characters below, capitalised exactly.
- `tag` is one of the 137 event tags below, written exactly. Taste tags need `_slightly` or `_very`.
- Example: `<Cloudy> headpat` → "Oh, you patted my head! I'm blushing, really, I'm blushing."
- Settings: `temperature` 0.8, `max_tokens` 40. Each call gives a different line.

Through the gateway (what the game uses): `POST /reaction` with header `X-Moonlit-Key` and body
`{"character": "Cloudy", "tag": "headpat", "n": 2}` returns `{"lines": [...]}`. `GET /health` needs no key.
The gateway refuses any other character or tag.

## Characters

| Name | Who | Voice |
|---|---|---|
| `Cloudy` | Fox, the town's baker | Shy, warm, apologetic, loves sweet and cozy, hates sour and ice |
| `Ember` | Fox, keeps the soul shrine | Silly-to-grand, lots of "!", "hihi", talks about the spirits |
| `Sabre` | Wolf, underground rock musician | Short, cool, rock metaphors, loves bitter |
| `Vex` | Cat, fashion critic | Formal, picky, dramatic, his coat and standards |
| `Razor` | Sabre's bandmate | Loud, blunt, impatient, slangy ("dude", "Yo") |
| `Sniper` | Sabre's bandmate, the quiet one | Very terse, dry, few words |
| `Haon` | Twin K-pop idol | In the game: poised and smooth, "darling" (see the note) |
| `Hajun` | Twin K-pop idol | In the game: bubbly, "Hiii", "Omg" (see the note) |
| `Apollo` | Studious regular | Calm, precise, deadpan, never uses "!" |
| `Valor` | Scatterbrained regular | Fast, rambly, sweetly confused, "hihi", "Woah" |

**Twins note:** the model learned Haon and Hajun the other way round from the final story scripts.
`ReactionService` swaps them when it asks the model, so in the game Haon sounds poised and Hajun bubbly.
If you call the model yourself, ask for `<Hajun>` to get the game's Haon, and the other way round.

Any other name is not supported: the model makes up a generic voice.

## What the game sends today

Only these moments ask the model for a line. Everything else in the full list below is understood by the model
but not hooked up in the game yet.

Everything customers say is also shown as subtitles low in the player's view while their speech bubble is out of sight
(the Drink Game's Subtitles setting: Off, When Bubble Hidden, or Always).

| In the game | Tag sent | Where |
|---|---|---|
| You wave at a customer (empty hand, about shoulder height or higher, swinging side to side) | `wave`; the third wave in a visit gets `wave_again`. They wave back again after 20 s | `DrinkGame.WaveBack`, `WaveDetector` |
| You pat a customer's head (empty hand over the head, moving, for half a second) | `headpat` (once every 6 s per customer) | `CustomerTouch` |
| You boop a customer's nose (fingertip, or controller tip, pushed onto it) | `boop` (once every 6 s per customer) | `CustomerTouch` |
| You ring the bell 3 times within 4 seconds | `bell_spam` | `DrinkGame.BellRung` |
| You ring the bell as a customer reaches the bar | `bell_welcome` | `DrinkGame.BellRung` |
| You ring the bell while a customer talks, with nothing to serve | `bell_interrupt` | `DrinkGame.BellRung` |
| You shake the tip jar (once bought, it stands on the counter) | `tip_begging` from the nearest customer (once every 10 s each) | `TipJar` |
| You spill a drink on the counter | `spill` | `DrinkContainer` → `Mishaps` |
| A glass or bottle hits the floor | `dropped_glass` | `FloorCatch` → `Mishaps` |
| A drink is refused (3+ penalties) | `refused` (only if the story script has no line for it) | `DrinkGame` serve |
| A drink is accepted, after the story is over (day 6 on) | `perfect`, a taste tag, `wrong_glass`, `wanted_ice` / `unwanted_ice`, `wrong_garnish`, `wanted_layered` / `wanted_mixed` | `ReactionTags.ForServe` |

Bell remarks come at most once every 15 seconds. Spills and drops get a remark every time, at least 8 seconds apart,
from the customer who spoke up least recently. A remark is said before whatever the customer was saying, which then
carries on.

During the 5 story days, served drinks use the writers' lines from the story scripts instead.
For a taste problem the game picks one tag: a known pair of problems gets its combined tag (`harsh`, `cloying`,
`sharp`, `watery`, `overpowering`, `muddled`), otherwise the biggest single one. Off by 1 is `_slightly`, 2 or more is `_very`.

**Where the line comes from:** while a customer walks in, the game asks the server for a few lines for the likely
tags (`perfect`, `refused`, `wave`, `headpat`, `boop`, `spill`, `dropped_glass`, `wrong_glass`, `wanted_ice`), so they show instantly.
With no server (or no line ready yet) it uses the 13,683 shipped lines in `Resources/Reactions/reaction_bank.json`.

## All 137 tags the model understands

### Taste of a served drink (they still take it unless the tag says refused)
`slightly` = a little off, `very` = clearly off. Each tag below exists twice: `<name>_slightly` and `<name>_very`.
- `too_bitter` too bitter for what they ordered
- `not_bitter` not bitter enough
- `too_sweet` too sweet
- `not_sweet` not sweet enough
- `too_sour` too sour
- `not_sour` not sour enough
- `harsh` too bitter AND not sweet enough
- `cloying` too sweet AND not sour enough (sugary, flat, no zing)
- `sharp` too sour AND not sweet enough (stings)
- `watery` everything too weak, tastes thin
- `overpowering` everything too strong, too intense
- `muddled` too sweet AND too bitter, the flavours fight

### Other things about a served drink
- `perfect` exactly what they ordered
- `fast_perfect` perfect AND served very quickly
- `perfect_slow` perfect, but they waited a long time
- `wrong_glass` right drink, wrong glass
- `unwanted_ice` ice in it, they did not want ice
- `wanted_ice` no ice, they wanted it cold with ice
- `wrong_garnish` wrong or missing garnish
- `wanted_layered` mixed together, they wanted it layered
- `wanted_mixed` layered, they wanted it mixed
- `refused` too many mistakes, they refuse it and ask for a redo
- `second_try_perfect` perfect right after they refused the first try
- `same_mistake_again` the same mistake as the last drink (give a gentle hint to fix it)
- `not_mine` the drink was put in front of them but was clearly meant for the other customer
- `hated_ingredient` the drink contains something they really dislike
- `served_empty` an empty glass was served
- `served_only_ice` a glass with only ice
- `served_garnish_only` a glass with only a garnish in it
- `known_other_drink` a real drink from the menu, just not what they ordered
- `invented` a drink that is on no menu at all, the bartender made something new
- `garnish_overload` three or more garnishes
- `many_layers` three or more layers
- `ice_mountain` a huge amount of ice
- `consistent` their usual, made exactly as well as last time
- `remembered_usual` the bartender made their usual before they even ordered
- `served_others_usual` they got the other customer's usual drink

### Arriving and leaving
- `arrive_first` first visit ever, sitting down
- `arrive_regular` they have been here before, sitting down
- `arrive_after_mistake` last visit their drink had a mistake (hint at it lightly)
- `arrive_after_perfect` last visit their drink was perfect
- `arrive_after_gift` last visit the bartender gave them a gift
- `back_after_absence` they have not been here for a while
- `last_visit` their last visit of the season (a little wistful)
- `leave_happy` leaving after a great visit
- `leave_ok` leaving after an okay visit
- `leave_unhappy` leaving after a bad visit (still polite to their own degree)
- `wave_goodbye` the bartender waves at them as they leave

### Things the bartender does
- `spill` spilled a drink on the counter
- `dropped_glass` dropped a glass
- `overflow` poured until it overflowed
- `tower_fell` a stack of glasses fell over
- `wave` waved at them
- `wave_again` waved at them again, third time this visit
- `bell_spam` rang the bell many times in a row
- `bell_interrupt` rang the bell while they were talking
- `bell_welcome` rang the bell right as they arrived
- `started_over` threw a half-made drink away and started again
- `reset_spam` pressed the reset button over and over
- `magic_cleanup` pressed reset and the whole bar tidied itself at once
- `fav_bottle` picked up a bottle they love while making their drink
- `hated_bottle` picked up a bottle they dislike while making their drink

### Gifts
- `gift_loved` a gift they love
- `gift_disliked` a gift they don't like (react in character, not cruel)
- `gift_late` a gift given a bit late, after the moment passed
- `gift_again` another gift, they already got one
- `gift_went_elsewhere` they noticed the bartender gave a gift to someone else instead
- `jealous_gift` the other customer just got a gift right in front of them

### Timing and streaks
- `waiting_long` their order has been waiting a long time
- `instant_serve` served almost instantly after ordering
- `just_in_time` served just before they would have given up
- `first_perfect_ever` the first perfect drink the bartender ever made for them
- `streak_3` the bartender just made three perfect drinks in a row
- `streak_broken` a long perfect streak just ended
- `first_of_night` they are the first customer tonight
- `last_of_night` they are the last customer tonight
- `idle_chat` a quiet moment, nothing happening, small talk
- `served_other_first` the other customer was served first though they waited longer
- `record_night` the bar is having its busiest, best night
- `slow_night` a quiet, slow night

### Two customers at the bar
- `same_drink_as_other` they and the other customer got the same drink
- `other_left` the other customer just left
- `sees_other_perfect` the other customer just got a perfect drink
- `sees_other_refused` the other customer just refused their drink
- `sees_other_gift` the other customer just got a gift

### Real world (from the player's clock and headset)
- `real_late_night` the player is playing very late at night
- `real_early` the player is playing very early in the morning
- `real_weekend` it is the weekend
- `real_halloween` it is Halloween
- `real_winter_holidays` it is the winter holidays
- `real_new_year` it is New Year
- `welcome_back` the player took the headset off and came back
- `hands_changed` the player switched between controllers and bare hands
- `first_session_today` the player's first visit today

### The bartender's head and body
- `turned_away` the bartender has had their back turned to them for a while
- `turned_back` the bartender turned back around after that
- `stared_at` the bartender is staring at them without doing anything
- `too_close` the bartender leaned in very close to the customer's face
- `hid_under_bar` the bartender ducked down below the counter
- `popped_up` the bartender popped back up from below the counter
- `looking_at_other` the bartender keeps looking at the other customer
- `looking_outside` the bartender is gazing out of the window at the moon
- `walked_away` the bartender walked away from the bar
- `afk` the bartender has not moved at all for a long time
- `head_tilt` the bartender tilted their head sideways
- `nod` the bartender nodded yes (react as if answered yes)
- `head_shake` the bartender shook their head no (react as if answered no)

### The bartender's hands
- `headpat` the bartender reached over and patted the CUSTOMER's head (not their own)
- `boop` the bartender reached over and booped the CUSTOMER's nose (not their own)
- `offered_snack` the bartender held a garnish out to them like a snack
- `peekaboo` the bartender covered their own eyes, peekaboo

### Props
- `bottle_mic` the bartender is holding a bottle like a microphone
- `bartender_drinks` the bartender drank from a glass themselves
- `cheers` the bartender clinked a glass against theirs
- `bottle_flip` the bartender flipped a bottle like a trick
- `tossed_behind` the bartender tossed something over their shoulder
- `juggling` the bartender is juggling a glass
- `tip_begging` the bartender is shaking the tip jar at them
- `air_drink` the bartender is shaking an empty shaker, an invisible drink
- `over_shaking` the bartender is shaking the shaker for far too long

### The bar
- `messy_bar` the counter is very messy
- `tidy_bar` the counter is spotless
- `fell_by_itself` something fell over with nobody touching it
- `cap_left_off` the shaker cap was left off
- `reading_menu_long` the bartender has been reading the drink catalogue for a long time

## Plain list

```
too_bitter_slightly
too_bitter_very
not_bitter_slightly
not_bitter_very
too_sweet_slightly
too_sweet_very
not_sweet_slightly
not_sweet_very
too_sour_slightly
too_sour_very
not_sour_slightly
not_sour_very
harsh_slightly
harsh_very
cloying_slightly
cloying_very
sharp_slightly
sharp_very
watery_slightly
watery_very
overpowering_slightly
overpowering_very
muddled_slightly
muddled_very
perfect
fast_perfect
perfect_slow
wrong_glass
unwanted_ice
wanted_ice
wrong_garnish
wanted_layered
wanted_mixed
refused
second_try_perfect
same_mistake_again
not_mine
hated_ingredient
served_empty
served_only_ice
served_garnish_only
known_other_drink
invented
garnish_overload
many_layers
ice_mountain
consistent
remembered_usual
served_others_usual
arrive_first
arrive_regular
arrive_after_mistake
arrive_after_perfect
arrive_after_gift
back_after_absence
last_visit
leave_happy
leave_ok
leave_unhappy
wave_goodbye
spill
dropped_glass
overflow
tower_fell
wave
wave_again
bell_spam
bell_interrupt
bell_welcome
started_over
reset_spam
magic_cleanup
fav_bottle
hated_bottle
gift_loved
gift_disliked
gift_late
gift_again
gift_went_elsewhere
jealous_gift
waiting_long
instant_serve
just_in_time
first_perfect_ever
streak_3
streak_broken
first_of_night
last_of_night
idle_chat
served_other_first
record_night
slow_night
same_drink_as_other
other_left
sees_other_perfect
sees_other_refused
sees_other_gift
real_late_night
real_early
real_weekend
real_halloween
real_winter_holidays
real_new_year
welcome_back
hands_changed
first_session_today
turned_away
turned_back
stared_at
too_close
hid_under_bar
popped_up
looking_at_other
looking_outside
walked_away
afk
head_tilt
nod
head_shake
headpat
boop
offered_snack
peekaboo
bottle_mic
bartender_drinks
cheers
bottle_flip
tossed_behind
juggling
tip_begging
air_drink
over_shaking
messy_bar
tidy_bar
fell_by_itself
cap_left_off
reading_menu_long
```
