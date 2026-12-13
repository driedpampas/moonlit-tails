# Story script format

The game plays each character's story from one Markdown file in `Unity/Assets/MoonlitTails/Resources/Story/`, named after them (`Cloudy.md`). To add a character:

1. Write their file in the format below and drop it in that folder.
2. Make a customer profile with the same display name (`Assets/MoonlitTails/Data/Customers`, **Create > Moonlit Tails > Customer Profile**). Its lines (hello, goodbye, refusal) are used after the story ends.
3. Add them to the **Customers** list on the `Drink Game` object, with their character model and `PROP_OrderTicket_02` as their ticket. For the cast in the story now, **Tools > Moonlit Tails > Set Up Story Cast** does steps 2 and 3 (`DevTools/Editor/StoryCastSetup.cs`); a new character model is built from its FBX with **Tools > VR Character > Set Up Character**.

Nothing else needs changing: the days are built from every file's appearance lines, and the store sells every file's gift. Press Play and check the Console: anything the game can't read is reported as a `[Moonlit] Story:` warning.

## The file

Each line the game reads is a bullet with a bold label: `- **Label:** value`. The labels are read loosely (case doesn't matter), and anything else in the file (notes, premise, theme) is ignored by the game.

```markdown
## Character
- **Name:** Vex
- **First appearance:** Day 1 - 3rd (Alongside Cloudy)
- **Intermediate appearance:** Day 2 - 4th
- **Last appearance:** Day 4 - 1st (Alongside Cloudy)
- **Usual drink:** Golden Standard

## Visit 1 — the opening
- **Dialogue before drink:** Greetings, (player)! [sparkle] Make it your best today.
- **Drink Request:** Limewire (Day 1 #4)
- **Dialogue after the drink:** That was immaculate.

## Visit 2 — the development
- **Dialogue before drink:** Should I take it more casually, or keep up the high-standard parade?
- **Drink Request 1 (Bitter):** Orange Tonic
- **Dialogue after the drink 1:** [sparkle] Precisely!
- **Drink Request 2 (Sweet):** Orchard Caramel
- **Dialogue after the drink 2:** Hmm... interesting.

## Visit 3 — the gift and resolution
- **Gift they would like:** A golden bell
- **Gift price:** 40 Coins
- **Reaction if the player buys it:** [sparkle] Oh wow...
- **Closing dialogue (Sweet):** [happy] Thank you, (player), for teaching me how to be kinder!
- **Reaction if the player cannot afford it or declines:** It's all good.

## Others
- **Order slightly wrong (1 Mistake):** Tastes just about right.
- **Order moderately wrong (2 Mistakes):** Something's missing...
- **Order has too many mistakes:** Sorry, but this is beyond acceptable for my taste.
```

### Character
- **Appearance lines** (any label with "appearance" in it, in order): `Day D - N`, the day and their place in that day's queue (1st, 2nd...). Notes in brackets after it are ignored, except "served first / second / third": characters with the same day and place come in together (three at most) and are served, and walk in, in that order (otherwise by file name). Two sit side by side; three take left, middle and right. The Nth appearance plays `## Visit N`, and a character can appear twice in one day.
- **Usual drink:** what they order on a visit with no drink request (the gift visit).

### Visits
- **Comes in with:** names of characters who walk in with them on this visit and stand at the bar without ordering (Sabre's bandmates on Day 1), then leave with them. They count toward the three at the bar.
- **Dialogue before drink:** said when they reach the bar.
- **Drink Request:** the drink's name in the catalogue (`Recipes.cs`); a note in brackets after it is ignored. One request is a plain order.
- **Drink Request 1 (Label)**, **Drink Request 2 (Label)**: a choice. The ticket shows both drinks, and the one served is the answer. Its **Dialogue after the drink 1** or **2** is said after it, and the label (Bitter, Sweet...) is remembered as their answer.
- **No drink request:** they order their usual drink.
- **Gift they would like** and **Gift price:** the gift goes on sale in the store the evening before this visit (the store has six rows, so only tomorrow's gifts show). Once bought it waits on the shelf under the recipe board. The player puts it on the customer's coaster and rings the bell: they say the **buys it** line and tip double on this visit's drink (so hand it over before the drink, or the closing line is missed). If it wasn't bought, they say the **declines** line when they arrive. A gift that isn't given on its visit is gone the next day.
- **Gift model** (optional): which little model the gift uses: marshmallows, talisman, bell, hairclip, scarf, bass, guitarpin, compass, figurine, tipjar or giftbox. Without it the model is picked from the gift's name, and a gift nothing matches is a wrapped box. If the player bought it, they say the **buys it** line when they arrive on this visit and tip double; if not, the **declines** line.
- **Closing dialogue:** said after their usual drink, if they got the gift. **Closing dialogue (Sweet)** plays only if their answer on the choice visit was Sweet. Otherwise they say their profile's goodbye.

### Others
Their lines for a drink with 1 mistake, 2 mistakes, and one they won't take (3 or more). **Wrong gift:** what they say when handed someone else's gift (it goes back to the shelf).

### In any line
- **Mood tags** for their eyes, anywhere in the line: `[happy]`, `[sparkle]`, `[shy]`, `[side-eye]`, `[confused]`, `[shocked]`, `[wince]`, `[neutral]`, and `[sad]` (the `> <` wince), `[shock]` or `[surprised]` (shocked). They play in order while the bubble shows.
- **(player)** becomes what customers call the player ("bartender", the **Player Name** on the `Drink Game` object).
- Quote marks around a line are dropped.
