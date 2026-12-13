# Drink game

How drinks are made in Moonlit Tails, the rules as the team agreed them, and where things live in the code.

## Playing it

Press Play in `MoonlitBar_VR.unity`. The game runs from the `Drink Game` object in the scene.

**The game runs in days, and follows the characters' scripts.** Four characters come in: Cloudy, Ember, Sabre and Vex. Each has a story file (see [Story scripts](#story-scripts)) that says on which days they come in, in which place in the queue, what they say and which drink they ask for. On Day 1 Ember comes in first, then Sabre, then Cloudy and Vex together. A character walks in from the door to the bar, says their line and orders; they stay until they get a drink they'll take, then pay, say their after-drink line and walk out, and the next one comes in. A drink that's too far off never sends them away: they say what's off and keep waiting. After the day's last customer the bar fades to black and a panel shows the day's takings, with a store; the next day starts when you press **Next day** (see [Between days](#between-days)). After the last scripted day (Day 5) the bar stays open: every character comes in once a day and orders a random drink.

**Two at once.** When two characters come in together they stand side by side, left and right of the middle spot (between it and the stools, so nobody stands inside a stool), each with a coaster in front of them and their own ticket on the rail. A glass on a side coaster goes to the one sitting there, so you choose who to serve first. The middle coaster gives a drink to whoever it suits best. They leave together once both are served.

**A choice.** On a character's second visit they ask you a question, and the ticket shows two drinks, one for each answer (for example Bitter: Orange Tonic, or Sweet: Orchard Caramel). The drink you serve is your answer: they say that answer's line. A drink that's "close enough" counts as the answer it's closer to.

**The gift visit.** On their last visit each character asks for their usual drink (Cloudy: Cozy Cup, Ember: Spirit Order, Sabre: Neon Storm, Vex: Golden Standard). If you bought their gift in the store they open it as they arrive, with sparkling eyes, and tip double for that drink; if not, they say it's fine. Vex's closing line plays only if he got the golden bell and you answered Sweet on his second visit.

**Speech.** Customers never show a wall of text: what they say plays one sentence at a time, each for as long as it takes to read comfortably (about 15 letters a second plus a beat, 2.2 to 7 seconds), then the next. A very short sentence is shown with the one after it, and a very long one is split at a comma. Their order (or the coins they paid) stays in small text under each sentence. Each sentence is also *said* in the character's own gibberish voice (see [Voices](#voices)).

**Grabbing from afar.** Each hand and controller has the XR Interaction Toolkit's default far ray: a thin white line shows what you're aiming at, and a pinch (hands) or the grip/trigger (controllers) pulls a bottle, glass, garnish or tool straight into your hand (**Far Attach Mode: Near** on the four Near-Far Interactors in `XR Origin Hands (XR Rig)`). The ray only reaches grabbable things: the panel, catalogue and store buttons are poke-only, and the bell ignores anything that isn't within 30 cm of it (`ServeStation.BellReach`), so aiming near it can't serve by accident.

**Walking.** Customers walk in and out with a real walk cycle, `Animations/Customer_Walk.anim`. It's made from nothing by **Tools > Moonlit Tails > Make Walk Cycle** (`DevTools/Editor/WalkCycleMaker.cs`) as humanoid muscle curves, so it fits each character's own proportions through their avatar. While they walk it replaces their idle (the tail and ears keep moving), and it's sped up to match the walking speed (**Metres Per Cycle** on `Drink Game`).

**Mistakes.** A drink with 1 or 2 penalties gets the character's own line for it ("I can roll with this", "You might've missed a few notes"), then their after-drink line. One they won't take gets their "too many mistakes" line.

**Everything is within arm's reach.** You stand at the front counter and don't need to step:
The front counter is laid out in the order you work, left to right, so your hands move in one sweep:
- **ice** on the front left: the ice well, with the scoop lying on it;
- **mixing** in the middle, on the bar mat: the Stir Cup on its left; the Shake Mixer on its right, with its cap standing in front of it; the bar spoon along the front edge;
- **garnish** on the front right: the garnish tray;
- **serve** further forward, in front of the customer: the coaster and the bell, and a coaster on each side for when two customers sit side by side;
- the **Serve Panel** (taste readout and the + / − adjustment) floating front-right above the garnish tray, about 0.7 m from your head (within reach of your right hand without stepping) and angled at you; your view down to the tray passes under it;
- on your left: the glasses, one of each kind (the spare copies are on the old stand at the far left);
- on your right: the ingredients on four **staircase stands**. Turn to face them and, left to right: the **Base** stand (Whiskey, Bourbon, Tequila), then **Bitter**, **Sweet** and **Sour**, each named on its front step with a coloured edge on every step. On each stand the drinks go in the crafting guide's order (see [Ingredients](MENU_AND_CHARACTERS.md#ingredients)), which is also lowest density first: the nearest step is the lowest and holds the smallest bottle. Bottle size shows density: density 1 is small (20 cm), 2 medium (27 cm), 3 large (34 cm);
- **behind you**, on the back counter under the How To Play sign: the paged **Drink Catalogue** (browse all 99 named drinks and ingredient stats, or poke **Order** to jump straight to the current customer's drink).

Nothing taller than the Stir Cup (22 cm) stands between you and the customer.

1. **Read the ticket** on the ticket rail (above the glasses). It's blank until a customer orders, then it shows their name, the **drink name**, the **coin tip**, and:
   - the three taste bars to hit;
   - Mixed or Layered;
   - the glass;
   - Cold and a garnish colour, if wanted.

   Need the steps for a named drink? Turn around to the **Drink Catalogue** board on the back counter and poke **Order** to jump straight to the active customer's recipe (or browse with **< Prev**, **Next >**, and **Section**).
2. **Pour ingredients.** Tip a bottle or carton over the **Stir Cup** (the blender jar) or the **Shake Mixer** (the shaker tin). One tip is 1 unit. Tilt it back up to pour again.
3. **Mix.** With two things in, combine them:
   - if their densities are the same, **stir** by swirling the bar spoon inside;
   - if they differ, **shake** by holding the cup and shaking it back and forth. The Shake Mixer needs its **cap** on first: let go of the cap near its mouth and it snaps on. Grab the cap to take it off again before you pour. While the cap is on, nothing pours in or out.

   The wrong method does nothing. The same ingredient can't go in twice.
4. **Fill the glass.**
   - **Mixed:** pour the Shake Mixer into the glass. The whole drink goes in at once.
   - **Layered:** pour from the Stir Cup. Each tip adds one layer. A 2-unit drink gives 2 layers, but the same drink counts only once, so pour one tip of it or all of them: the taste is the same. Then make another drink and pour it on top.
   - A mixed drink can also go from one vessel into the other, to combine it with more.
5. **Finish the glass.**
   - Dip the ice scoop in the ice well, then bring it to the glass: the drink becomes **Cold**.
   - Let go of a fruit slice near the rim: it sticks there and gives the drink its **colour**.
6. **Serve.** Put the glass on a serve coaster (the middle one, or a side one when two customers sit side by side). Let go of it close to or just above the coaster and it snaps on, upright and in the middle, and stays there until you pick it up.
   - The panel next to it shows the final taste and has **+ / −** buttons for the end-of-drink adjustment: 1 point for a mixed drink, 2 for a layered one.
   - Ring the **bell** to serve (press it down with a finger, or pinch it). There's no Serve button. One ring serves every filled glass on a coaster.
   - Every difference from the order is a **penalty point** (see [Penalties and pay](#penalties-and-pay)).
   - Fewer than 3 penalties: the customer pays (all of their tip, 75% with 1 penalty, 25% with 2), says what was off if anything, says their after-drink line, then leaves.
   - 3 or more: they won't take it. They say what's off, their ticket shows a tip, and they wait for another try. The drink stays in the glass.
   - The panel's top line shows the day (moon icon), your coins (coin icon) and the drinks served (glass icon). Tickets and customers show tips and pay with the coin icon too. The icons are the sprite asset `TextMesh Pro/Resources/Sprite Assets/MoonlitIcons` (image: `MoonlitTails/UI/Icons/MoonlitIcons.png`); use them in any text as `GameVisuals.CoinIcon`, `GlassIcon` or `MoonIcon`, and the three tastes as `BitterIcon` (a coffee bean), `SweetIcon` (a wrapped candy) and `SourIcon` (a lemon).

**Putting things back.** Every prop has a home spot. While you hold it close to that spot, a **white ring** shows there: let go and it snaps into place. Whatever is in your hand passes through everything else, so it can't knock other props over.

To empty anything, tip it out over nothing. The big red **DO NOT PUSH** button on the front counter (far left, past the ice well) puts every prop back where it started, even one in your hand or behind the bar. What's in the glasses and cups stays. **R** on the keyboard does the same.

The rules are on a sign on the back wall right behind you, where the round cocktail logo was, so you can read them from behind the bar. The logo is still in the bar prefab: its three pieces are just switched off in the scene. The chalkboard on the far wall shows the same rules.

**Labels** show only while your hand is near: about 20 cm from a glass or the ice scoop, and 40 cm from the Stir Cup and Shake Mixer (you pour into those from above). A **bottle's tag** shows only on the one bottle your hand is over: each hand shows the tag of the bottle nearest to it, and only within 8 cm of that bottle, so reaching along a stand shows one tag at a time. The tag gives the ingredient's name and its taste as icons with numbers: a coffee bean for bitter, a candy for sweet, a lemon for sour (a taste of 0 is left out). A message (like "Shaken!") shows anyway while it lasts. Each label has a see-through black backdrop that fits its text, so it's readable against anything. The distance is **Show Near Hand** on a *Drink Container* and **Tag Radius** on an *Ingredient Source*; the backdrop's look is in `Resources/Moonlit/FloatingLabel.prefab` and `LabelBackdrop.mat`. The buttons are stock XR Interaction Toolkit poke buttons: press them with a fingertip, or with a controller's tip. With the XR Interaction Simulator, poke them with a simulated hand or controller.

## Between days

When the day's last customer leaves, everything fades to black. The bar, the customers and their labels switch off; only your hands and a panel in front of you stay. Nothing happens in the bar until you choose what to do next. The panel shows the day: the coins you earned, the drinks you served, the coins in your purse, any gifts you've wrapped, and which day is next. It has two buttons:

- **Go to the store:** spend your coins.
  - There's a gift for each character, the one their script asks for (marshmallows for Cloudy, a golden bell for Vex, a guitar pin for Sabre, a spirit paper talisman for Ember). It waits for their gift visit: they thank you for it and **tip double** for that drink.
  - The **tip jar** (bought once) adds 2 coins to every drink you serve from then on.
  - A Buy button says *Need more* when you can't afford the item, *Wrapped* when that gift is already waiting, *Too late* once that character's gift visit has passed, and *Owned* for the tip jar once it's bought.
  - **Back** returns to the summary, and **Next day** is on the store page too.
- **Next day:** the bar fades back in and the next day's first customer walks in.

The panel is `Prefabs/UI/DayBreakPanel.prefab`, with the *Day Break* component (`Gameplay/DayBreak.cs`). The scene's `Day Break` object is the Drink Game's **Day Break Screen**. What's for sale is its **Items** list, plus the gifts from the story files, which the Drink Game puts on sale when the game starts (they replace any gifts in the list). Each item has a name, a short line under it and a price, and is one of two kinds:
- a **Gift**, with who it's for (their number in the Customers list) and what they say when they get it;
- the **Tip Jar**, with the coins it adds to each drink.

The panel has six store rows: to sell more, add rows to the prefab. The fade is a black sphere around the head (`Resources/Moonlit/FadeBlack.mat`). Without a Day Break screen, the Drink Game falls back to the old card over the bar and starts the next day by itself after a few seconds.

## Rules

Based on the drink crafting guide, with the team's answers to the open questions (6 Nov 2026).

Each character's usual drink is made with these rules: see [Their drinks](MENU_AND_CHARACTERS.md#their-drinks).

| Rule | Value |
|---|---|
| Stats | Bitter, Sweet and Sour. They can be negative. |
| Base Value (density) | The highest single stat. |
| Pour | 1 unit. Mixing adds up the units of both parts. |
| Self-mixing | The same ingredient can't be mixed with itself. |
| Stir or shake | Equal densities need a stir. Different densities need a shake. The wrong one does nothing. Adding the base drink at the end follows the same rule, so it isn't always shaken. |
| Vessels | The Shake Mixer pours a mixed drink; the Stir Cup pours layers. |
| Layers | Only prepared drinks (a base plus at least one modifier) can be layered. The same drink poured on itself makes that layer thicker. |
| Layer collapse | Touching layers of *different* drinks collapse if their densities are equal, or if they share fewer than **2** positive points. Only those two layers add nothing. Switched off for now (`Layering.CollapseEnabled`). |
| Layered score | The **sum** of every different drink in the glass, each counted once (29 Nov 2026; it used to be the average × 1.5). A layer of 2 Sweet under a layer of 4 Sweet is 6 Sweet. Pouring a drink that's already in the glass again, anywhere, adds nothing: two layers of the same 2 Sweet drink stay 2. So layered orders ask for bigger stats. |
| Glasses | Short = 3 units (Shot). Medium = 4 (Rocks, Mug, Coupe). Long = 5 (Highball, Martini, Wine). |
| Adjustment | Mixed: 1 point. Layered: 2 points in total. Applied at the very end. |
| Same stats, different recipes | They count as different drinks. Several recipes can make the same order. |
| Penalties | 1 for every point a stat is off from the order, plus 1 each for the wrong method (mixed or layered), the wrong glass, missing Cold, and the wrong garnish. Extras the customer didn't ask for cost nothing. |
| Pay | Each order has a random tip (8 to 15 coins for now; later it will depend on your relationship with the customer). 0 penalties pay all of it, 1 pays 75%, 2 pay 25%, rounded to the nearest coin. At 3 the customer refuses the drink and waits for another. |

### Penalties and pay

The team's rules (29 Nov 2026). For example, an order for 1 / 2 / 0, Cold, Lime garnish, in a Rocks glass:

| Served | Penalties | Result |
|---|---:|---|
| Exactly that | 0 | Takes it, pays the whole tip (say 12) |
| 1 / 3 / 0 (Sweet off by 1) | 1 | Takes it, pays 75% (9) |
| 1 / 4 / 0, or 0 / 3 / 0 | 2 | Takes it, pays 25% (3) |
| 1 / 3 / 0, not Cold, no garnish | 3 | Refuses it, keeps waiting |

The +/− adjustment panel stays, so you can still fix a stat before serving. The tip range (8 to 15) is a placeholder: change it, and the percentages, on the `Drink Game` object under **Money**. The list of percentages also sets when a customer refuses: one penalty more than the list covers. The rules are `Finishing.Penalties` and `PayRules` in `Scripts/Drinks/Finishing.cs`.

## Faces

Customers react with their eyes. Every character uses the same small set of cartoon eyes, so a new character gets them all without new art.

| Expression | When |
|---|---|
| **Happy** `^ ^`, with hearts and sparkles floating up | A perfect drink (0 penalties). A "close enough" drink gets no reaction. Also when you **wave** at them (see below). |
| **Sparkle**: a star on each eye, with sparkles and hearts | They arrive to a gift you bought them, or a script line is tagged `[sparkle]`. |
| **Confused**: a head tilt and a **?** beside the head | They refuse a drink. Polite, never cross. |
| **Shocked** `O O` | You drop something on the floor, pour a drink out over nothing, or a mix fails (wrong method, or an ingredient with itself). Everyone at the bar reacts. |
| **Side-eye**, **Shy** (blush), **Wince** `> <` | Story beats only: put a tag in a script line, like `Hello! [shy] May I sit here?` The tag isn't shown, and tags anywhere in a line play in order while the bubble shows, each about when you'd read that part. Any expression name works as a tag (`[side-eye]`, `[shy]`, `[wince]`, `[happy]`...), plus the writers' words `[sad]` (the wince) and `[shock]` or `[surprised]` (shocked). On a perfect drink the happy face comes first, then the tagged moods. |

**Waving.** Raise an empty hand to about head height in front of you and swing it side to side (left, right, left within a second and a half, about 7 cm each way). The customer walking in or waiting at the bar smiles and says hi; their order stays in the bubble under the hello. Once per visit. A hand holding something never counts, so shaking a drink isn't a wave. It only runs while a customer is walking in or waiting, and stops once they've waved back; it reads the two hand positions and does a few sums, no physics. The settings (swing size, turns, time window, how far below the eyes still counts, the hellos) are **Wave** and **Wave Hellos** on the `Drink Game` object; the code is `Gameplay/WaveDetector.cs`.

Each expression lasts a few seconds, then the normal eyes come back and keep blinking. The eyes are flat sprites over the blank face: while one shows, the character's own eye parts (the materials with "Eye" in their names) are hidden. Sparkle and Confused keep the character's own eyes.

To give a new character faces, add the *Face Expressions* component to the root of its prefab. If their hair covers an eye (like Vex's), set **Covered Eye** so no sprite is drawn over the hair. It finds the eyes by itself when added (or from its menu: **Find eyes**), from the eye materials and the `Head` bone. The sprites are one 512 px sheet, `Resources/Moonlit/Expressions.png`, drawn by `Characters/Expressions/Source~/make_expressions.py` (run it with Python and Pillow after changing a drawing), with one material, `Resources/Moonlit/Expressions.mat`. To trigger an expression from code, call `DrinkGame.Face(seat, expression, seconds)`, or `Show` on the component. To report another kind of accident, call `Mishaps.Report(position)`.

## Voices

Every character speaks in an "animal crossing" style gibberish voice, made entirely in code (`Gameplay/CustomerVoice.cs`), with nothing recorded. It follows the usual animalese recipe, with synthesis in place of recorded letter sounds:

- Each sentence is cut into syllables (groups of vowels). Each syllable gets a short consonant sound (a hiss for s, f and h; a click for p, t and k) and then a voiced vowel.
- **Pitch, per syllable:** the voice's base pitch, plus a step set by the syllable's letters (so the same word always sounds the same), a little random wobble, and a hop for bouncy voices.
- **Melody, per sentence:** a statement falls at the end, a question rises, and an exclamation sits higher and runs faster. Commas and full stops leave pauses, and "..." slows down.
- **The vowel itself:** a few harmonics of that pitch, each as loud as the vowel's formants (a, e, i, o, u) allow, shifted per voice, with vibrato, breath noise and a soft envelope.

It's made once when a sentence shows (about a millisecond or two) and plays from the character's head; nothing runs between sentences. Each character's voice is the **Voice** section of their profile (`Data/Customers/<Name>.asset`):

| Character | Voice |
|---|---|
| Cloudy | High (345 Hz), soft and breathy, bouncy, unhurried, gentle endings. |
| Ember | High (300 Hz), bright, fast, with big leaps and vibrato: energetic and soulful. |
| Sabre | Low (165 Hz), a little raspy, flat melody, endings that drop: melancholic. |
| Vex | Middle (215 Hz), clear, slightly bouncy, long dramatic pauses at commas. |

## Story scripts

The game follows one Markdown file per character in `Unity/Assets/MoonlitTails/Resources/Story/` (`Cloudy.md`, `Ember.md`, `Sabre.md`, `Vex.md`). The format, and how to add a character, is in [Characters/STORY_FORMAT.md](Characters/STORY_FORMAT.md). In short:

- the **appearance** lines (`Day 2 - 3rd`) are the schedule: each day's queue is sorted by place, and two characters with the same place come in together;
- the Nth appearance plays `## Visit N`;
- `(player)` in a line becomes "bartender" (**Player Name** on the `Drink Game` object);
- a character's file is matched to the customer whose profile has the same display name (`Data/Customers/<Name>.asset`, which also holds their hello, goodbye and refusal for the free-play days).

A file that can't be read properly (a drink name that isn't in the catalogue, a day that can't be read) is reported as a warning in the Console when the game starts, and the smoke test fails on it.

## Where things live

| Folder or file | What |
|---|---|
| `Unity/Assets/MoonlitTails/Scripts/Drinks/` | The rules as plain C# with no Unity dependency: ingredients, mixing, layering, glasses, adjustments, order checking, the 99-drink recipe catalogue (`Recipes.cs`) and the order generator. |
| `Unity/Assets/MoonlitTails/Scripts/Runtime/Gameplay/` | The VR side: pouring, containers, the stir spoon, ice, garnish, the serve station, the drink catalogue board, orders and labels. |
| `Gameplay/DrinkGame.cs` | The night at the bar: customers coming and going (alone or two together), their scripted lines and orders, tickets, serving, and the reset. It's on the `Drink Game` object in the scene, where the customers, their **Walk Path**, the **Side By Side Spots** and **Tickets**, the serve panel, the reset button and the chalkboard text are set. The walk path is a list of markers from the door to the bar (`MK_Spawn_L`, `MK_Queue_L1`, `MK_CustomerApproach`, `MK_CustomerSpot_C`): move a marker or add one to change the way in. Two customers together walk the same path but end at `MK_CustomerSpot_L` and `_R`, with tickets `PROP_OrderTicket_01` and `_03`. Walk speed, the bob, and the waits are fields next to it. The rules sign on the back wall is just a prefab in the scene; no script uses it. |
| `Gameplay/CustomerVoice.cs` | The customers' generated gibberish voices. See [Voices](#voices). |
| `Gameplay/StoryScript.cs` | Reads the story files and builds the days from them. See [Story scripts](#story-scripts). |
| `Gameplay/ServeStation.cs` | The serve coasters (the middle one, and the side ones at `MK_ServeSpot_L` and `_R`) and their panel (`Prefabs/UI/ServePanel.prefab`): the coaster snap, the taste readout, the adjustment buttons, the bell (which serves), the always-visible day, coins and drinks counter, and serve result/penalty feedback. |
| `Gameplay/DayBreak.cs` | The pause between days (`Prefabs/UI/DayBreakPanel.prefab`): the fade to black, the day's summary, the store, gifts and the tip jar. See [Between days](#between-days). |
| `Scripts/VRCharacters/Runtime/FaceExpressions.cs` | The customers' eye expressions. See [Faces](#faces). |
| `Gameplay/DrinkCatalogue.cs` | The paged in-world Drink Catalogue board (`Prefabs/UI/DrinkCatalogue.prefab`): browse the 4 character signatures, 95 daily recipes (`Scripts/Drinks/Recipes.cs`), and ingredient stats with poke buttons, or jump straight to the current customer's order. |
| `Prefabs/UI/` | The serve panel (`ServePanel.prefab`), the paged drink catalogue (`DrinkCatalogue.prefab`), the rules sign (`RulesSign.prefab`), the Day Break panel (`DayBreakPanel.prefab`), and their flat-colour materials. The reset button and the chalkboard text are plain objects under `Drink Game` in the scene. |
| `Environment/Bar/Props/Bottles/` | The ingredient bottles' meshes, materials and label atlas, and in `Source~/` what they're made from (see below). |
| The prop prefabs (`Environment/Bar/Prefabs/Props`) | **What each prop is**: the ingredient on each bottle's *Ingredient Source*, the kind, name and length on each glass's *Drink Container*, the colour on each *Garnish*. |
| `Data/Customers/` | What each customer says, one *Customer Profile* asset each. **This is placeholder writing** for the old placeholder customers: replace it with the real characters in [Docs/Characters](Characters/). |
| `Tests/DrinkRules.Tests/` | Rules tests, including the characters' usual drinks: `dotnet run`. |

**Ingredients and bottles.** Each ingredient has its own bottle, `Environment/Bar/Prefabs/Props/Bottles/PROP_Bottle_<Ingredient>.prefab` (for example `PROP_Bottle_GrapefruitAcid`). Its name is printed big on a paper label, which faces you on the stand. The taste numbers aren't on the label: they're on the floating tag that shows when your hand is over the bottle. The spare copies in the fridge are the same prefabs, named `..._Spare` in the bar.

The bottles are generated, not modelled. Their shapes, colours and labels are written down in `Environment/Bar/Props/Bottles/Source~/bottles.json` (Unity skips folders ending in `~`). To change one:
1. Edit its entry in `bottles.json`: the shape profile, the label's size and place, the colours, and how full it is.
2. Run `node make_labels.js` in that folder. It redraws every label, and the colour strips the glass is painted from, into `Bottles/BottleAtlas.png`. It needs Microsoft Edge, which it runs without a window. Each label's design is in the script.
3. In Unity, run **Tools > Moonlit Tails > Art > Rebuild Bottles**. It rebuilds the meshes and colliders (`Bottles/Meshes/`), updates the prefabs and turns the bottles on the stands so their labels face you. Each bottle stays in the middle of its step. It keeps every asset's GUID, so the bar and the scene keep their links.

How the tags, the liquid in a glass, the ice cubes and the pour stream look is set in four small prefabs in `Unity/Assets/MoonlitTails/Resources/Moonlit/` (`FloatingLabel`, `Liquid`, `Ice`, `PourStream`); the game makes copies of them as it needs them. To change what a bottle pours, open its prefab and pick another **Ingredient** on its *Ingredient Source*.

**Adding a prop to the game:** open its prefab (it needs a collider, a Rigidbody, an XR Grab Interactable and a Prop Respawn, like the others) and add one component:
- a bottle or carton: **Ingredient Source**, then pick the ingredient;
- a glass: **Drink Container**, Kind *Glass*, a Variant name (what customers ask for, e.g. *Highball*) and a Length (Short holds 3 units, Medium 4, Long 5);
- a fruit slice: **Garnish**, with its colour name (e.g. *Lime*);
- a cap: **Container Cap**. It snaps onto any Stir Cup or Shake Mixer that has **Needs Cap** ticked on its *Drink Container*. That vessel then can't be shaken without it.

Then run **Tools > Moonlit Tails > Automation > Check Scene** to see it listed.

**Buttons.** Each button is a trigger Box Collider with an *XR Simple Interactable* on the **Poke** interaction layer, an *XR Poke Filter* (Poke Direction = the way the finger moves: *Z* for the panels, *Negative Y* for the reset dome and the bell) and the Starter Assets *XR Poke Follow Affordance*, which moves the child *Visual* in as it's pressed. The serve panel's + / − buttons call the Serve Station through their **Select Entered** event, set in the prefab; serving is the bell's job. The drink catalogue's four buttons (`< Prev`, `Next >`, `Section`, `Order`), the reset button (Drink Game's *Reset Button* field) and the bell (Serve Station's *Bell* field) are subscribed to in code. The bell is also on the Default layer, so a pinch rings it too. Hands poke on every layer; the controllers' Poke Interactors are set to Default + Poke in the scene.

**One script per job.** A small behaviour that belongs to one thing goes in that thing's script as a method, not in its own component: the coaster snap is part of Serve Station, the taste bars are a field type (`StatBarsView`), and the order book is part of Drink Game. A new component is worth it only when it goes on many different objects (like *Prop Respawn*) or is a different job.

## Testing

- **Rules:** `cd Tests/DrinkRules.Tests && dotnet run`. If the .NET workload resolver is broken on your machine, run `MSBuildEnableWorkloadResolver=false dotnet run` instead.
- **Tools > Moonlit Tails > Automation > Check Scene:** lists which prop got which role, warns about anything missing, checks the bar pieces, and checks that the Drink Game object and the serve panel are fully wired.
- **Tools > Moonlit Tails > Automation > Play Smoke Test:** plays the scene and makes drinks by moving the real props: pours, mixing, stirring, the shaker cap, a mixed and a layered glass, ice, garnish, adjustments, serving, the coaster snap and the reset button. It checks that the four story files are read with no problems, the days they make (who comes in when, and who together), a choice and a closing line read from them, and mood tags in the middle of a line. It also checks Day 1's first customer (Ember, ordering a Caramel Cola), the Drink Catalogue poke buttons, the customer loop (full tip on 0 penalties, 75% tip on 1 penalty, refused drink served by bell paying 0 and staying in the glass), and floor recovery. It checks that a hand shows only the tag of the bottle it's over, and the customers' faces: confused at a refused drink, shocked when a drink is poured out, no reaction to "close enough", sparkling at a gift and happy at a perfect drink. It waves a stand-in hand: a low swing at the counter doesn't count, a raised one gets a smile and a hello. It also runs the pause between days: the fade to black, the summary, buying in the store (and not buying what you can't afford or already have), Next day, then Day 2's choice visit (Cloudy: serving the Cola Quake answers Sweet, and the tip jar's coins), and skips to Day 4: Cloudy and Vex sit side by side with their own tickets, open the gifts bought on Day 1 (double tip), order their usual drinks, and a drink on a side coaster goes to the one sitting there. It aims the real right controller at a glass from 1.5 m: the ray picks the glass but never the bell, and a pinch brings the glass into the hand. It presses the panel buttons, catalogue buttons, the day break buttons, the bell and the reset button through their XR Interaction Toolkit events.
- **Tools > Moonlit Tails > Automation > Audio Play Test:** plays the scene and checks its sounds: every clip on *Bar Audio* is set and comes from `Sound/`, the two bar songs each play twice before switching, customers come in with one door sound and footsteps at their feet (pitches a little different, none while they stand), the ice tray and ice pour, the garnish pop, the coaster clink, a bottle shattering on the floor (and the ice scoop not), a distance grab with the right controller (and no sound for a grab in the hand), a bottle let go near its place clinking back, and at the end of the day the end-of-day sound, the bar song fading out and the shop music fading in, a purchase sound, and the music swapping back on the next day. Headless (no display needed): `Unity -batchmode -nographics -projectPath Unity -executeMethod MoonlitTails.EditorTools.BarAudioPlayTest.RunBatch -logFile -`
- **Headless:** run the smoke test from a terminal. Exit code 0 means it passed.
  ```
  Unity -batchmode -nographics -projectPath Unity -executeMethod MoonlitTails.EditorTools.DrinkPlaySmokeTest.RunBatch -logFile -
  ```

  This needs the editor to be closed. It switches off the XR Interaction Simulator, because the simulator's menu crashes without a display. The scene is never saved.
