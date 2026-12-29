# AnWa-Pipe Manual

AnWa-Pipe plans the pipework of a swimming pool in 50 mm PVC-U. Your plan becomes a cutting list, a shopping list with prices, building drawings and exploded views.

> **Before the first cut:** Dimensions from the shop are non-binding, and some are missing there. Lengths that depend on an unconfirmed dimension are marked. Measure those parts on a sample before you cut pipes. The program does not replace a specialist. Electrical work belongs in the hands of a qualified electrician.

## Contents

- [First steps](#first-steps)
- [Room and pool](#room-and-pool)
- [Devices](#devices)
- [Pipe runs](#pipe-runs)
- [Lay pipes automatically](#lay-pipes-automatically)
- [Flow and checks](#flow-and-checks)
- [Cutting and shopping](#cutting-and-shopping)
- [Drawings](#drawings)
- [Library](#library)
- [Planning with Claude](#planning-with-claude)
- [Files and settings](#files-and-settings)
- [Troubleshooting](#troubleshooting)

## First steps

The program starts with an example room. Change anything in it to try things out. **Open an example** also offers an example with a pool.

![Planning with the example](images/planning.en.png)

How to make your own plan:

1. Open an empty room with **New plan** and enter its dimensions under **Room and pool**.
2. Add doors and wall openings, then the pool.
3. Place the devices and enter their dimensions from the data sheets.
4. Connect the ports by hand or let the program lay all pipes.
5. Work through the list **Problems** at the bottom left.
6. Measure the parts with unconfirmed dimensions and enter the values in the library.
7. Save the cutting list, the shopping list and the drawings.

The upper view shows the plan in 3D: the right mouse button turns it, the wheel zooms. Below is the drawing as a floor plan, from the front or from the right. There the wheel zooms too, the right or middle mouse button moves the view, and **Show the whole drawing** resets it. The right side shows the properties of what is selected. **X-ray view** makes devices and fittings transparent and shows the pipes inside them.

| Key | Effect |
|---|---|
| Ctrl+O, Ctrl+S | Open, save |
| Ctrl+Z, Ctrl+Y | Undo, redo |
| Ctrl+click | Choose another part, or take it away again |
| Click on nothing | Deselect a chosen connection or part |
| Shift while you drag in 3D | Move a device up or down |
| Del | Remove the chosen parts, pipe run or device |
| Enter | Accept the preview of a pipe run |
| Esc | Stop building, cancel a connection that you have started, a preview or a movement |
| F1 | This manual |

## Room and pool

All lengths are in millimetres. X runs from the left to the right wall, Y from the front to the back wall, Z from the floor upwards.

- **Doors and openings:** The distance counts from the left end of the wall, or from the front end for the left and right walls. Pipes must not run through a door.
- **Pool:** rectangular or round, with its inner dimensions. Its position is the front left corner, measured from the front left corner of the room. The value is negative when the pool is left of the room or in front of it. **Rim Z** is the height of the rim above the floor of the room.
- **Frame pool in cm:** seven usual sizes. The program places the pool on the ground beside the room and enters its supports and its water level. The dashed edge in the drawing is the area of the supports. The program does not know where the single supports stand; check on site that a pipe fits between them.
- **Built-in parts:** Skimmers, inlets and floor drains sit in a wall or the floor of the pool and move with it when you change the pool.

Where a pipe run leads from the pool into the room, you place a passage in the wall.

## Devices

**Add a device** (the plus sign next to "Devices") offers a pump, filter, UV lamp, electrolysis cell, skimmer, inlet and more. Most of them are placeholders with assumed dimensions. Enter for your device:

- **Dimensions and position**, and the place of every connection. Then tick **Dimensions are from a data sheet or measured**. Until then the connected pipes count as unconfirmed.
- **Type of the connection:** glue socket or glue spigot 50 mm, female or male thread 1 1/2 or 2 inch. The program chooses couplings and adapters itself. Only the 2 inch male thread has no part; add an own one for it. **Union included** means that the device can be disconnected without another part.
- **Function**, for a pump the **curve** from its data sheet, for other devices the **Kv value** and the limits of the flow. The calculation of the flow uses them.
- **Free space for maintenance:** the room that is needed, for example, to change the lamp of the UV device or to empty the basket of the pump.

Some devices are already there with the data of their makers: a skimmer of AstralPool, **Heat pumps** of Silverline, UV lamps of Pool Total and AquaForte, and the salt system QS1200 of Intex. The library names under **Sources** which values are estimated. Measure these at the device before you cut pipes.

A heat pump stands outside. Place two wall passages for it, one for each direction.

You drag devices with the mouse in every view. In 3D they slide over the floor; with Shift they move up and down. Their connections snap to guide lines when they are aligned with another connection or a pipe. The pipe runs follow. If there is no longer enough space for the elbows, the program finds a new course.

### Turning devices

![A turned pump](images/device.en.png)

Choose a device. Under **Turn** there is a row for every free axis: **−15°** and **+15°** turn in steps, and the field between them takes any other angle. The lowest point keeps its height, so a device on the floor stays on it. **Straighten** puts it upright and parallel to the walls again.

- Standing and hanging devices turn around X, Y and Z.
- Built-in devices are held by their wall or the floor. They only turn around the axis across it.
- Connected pipe runs follow. If the old course no longer fits the direction of the connection, the pipe run gets a new one with the elbows it needs. Ctrl+Z takes this back.

Plans with freely turned devices can only be opened with version 1.4.2 or newer.

**Save to the library** keeps a device with all its data, so that you can use it in other plans.

Under **Ready-made modules**, one click adds ball valves at all connections of the device or a bypass with three ball valves.

## Pipe runs

Click a green connection and then a second one. They are marked with 1 and 2. If they are in one line, a straight pipe with the length that fits joins them at once. Otherwise nothing is laid, and the right side shows what is missing.

![Two chosen connections](images/connect.en.png)

- **Align:** Under **Align the two connections** you find the distance in every direction. Click the device or pipe run that should move. Then **Join with a straight pipe** appears.
- **Join with elbows:** **Propose courses** shows a preview and up to six courses with corners and length.

In the preview, **Other course** shows the next one, **Accept** adds the pipe run. The program inserts elbows, adapters and couplings by itself. If you click a pipe second, you get a branch with a tee.

![Preview of a pipe run](images/course.en.png)

- **Remove a small offset** appears when the connections are nearly aligned. The program states how many elbows the whole plan saves and which other pipe runs change.

- **Move:** Drag a pipe, an elbow, a tee or a valve in any view. They snap to guide lines too. If the mouse shows a stop sign, the connections hold the part.
- **Align the two parts:** Click a part, then a second one while you hold Ctrl. On the right you choose what moves.
- **Obstacle:** Select the section, then **Lead the pipe around something**.
- **45° elbows:** A corner can have two 45° elbows, and an offset can run diagonally. Both lower the loss of pressure.
- **Flexible hose:** A pipe run is either all pipe or all hose. The bend radius is checked, the ends are clamped or glued.
- **Insert a part:** Ball valve, union, check valve, electrode holder, saddle and other parts go into a straight section.
- **Modules for the whole pipe run:** electrode holder with dosing point, connection of all free inlets, or of all free skimmers and drains.

### Building by hand

![Attaching parts to a connection](images/build.en.png)

Click a green connection. On the right, **Attach a part** lists only the parts that fit to it, elbows and tees with their direction. After each part the plan continues at its free end until you click **Stop here**. Open ends and open branches stay green and are in the list of problems until you connect them or close them with a cap.

- **Length of a pipe:** A new pipe is 50 cm long. As long as the pipe run has an open end, **Cut length in mm** changes each of its pipes. Otherwise the length follows from the connections.
- **Connect:** Click an open end and then a second connection. If both are in one line, they become one pipe with the length that fits. Otherwise you align them or ask for courses with elbows.
- **Change a part:** Click it in the 3D view or in the drawing. On the right you move it as long as the pipes beside it leave room, or choose a part with the same connections under **Exchange for another part**.
- **Delete a part:** Del or **Remove this part**. Pipes in one line become one pipe, all others get an open end. Choose a whole pipe run in the list on the left.

### Turning fittings and building at an angle

![Turning an elbow](images/turn.en.png)

Click an elbow, a tee or a part in a pipe. **−15°** and **+15°** turn it around the pipe step by step, and **Angle around the pipe in °** takes any angle. 0° is upwards, or to the front at a vertical pipe. After you attach an elbow, the same fields are right above the next parts.

- **What turns along:** everything behind it up to the open end. A connected branch gets a new course.
- **What is fixed:** If a pipe run is connected at both ends, they decide how its elbows are turned. Take out a pipe behind the elbow, turn it and connect it again.
- **Slanted courses:** If two connections are offset in two directions, the program also proposes a course with one slanted pipe. This saves elbows. Automatic laying keeps all pipes parallel to the walls.

Slanted pipes are in all lists with their exact length. The table **Slanted pipes** adds the way in every direction, the slope and how the elbow is turned.

### Pipe clips at the wall

Insert a pipe clip into a section and choose a wall, the floor or the ceiling under **Screwed to**. The clip then sits there, and the pipe moves to its distance. If devices hold the pipe, nothing moves by itself: the program names the devices and the distance, and you click what should move. If the pipe is later too close or too far away, the problems tell how many millimetres are missing.

### Parts list

The parts list on the right shows every cut length. That is the length to saw: the part inside the sockets is included.

- **Select:** Choose several parts with Ctrl or Shift. They are highlighted in the 3D view and in the drawing. The arrow in front of equal parts shows them one by one.
- **Delete:** Del removes the chosen parts. Only couplings between two stock pipes stay, because they follow from the length of the stock pipes.
- **Consumable** marks glue and cleaner, because they are not installed.

## Lay pipes automatically

The magic wand in the toolbar lays all pipes of the circuit: skimmers and floor drains, pump, filter, water treatment, inlets. The devices need a function first.

![Compare variants](images/variants.en.png)

You see several variants with price, glued joints, flow and hints beside your current plan. Existing pipe runs can stay, and ball valves and bypasses are added on request. Anything that could not be connected is named with the variant.

No device moves without your choice. If a small offset needs extra elbows, the program names the device and the distance. A click moves it and calculates the variants again.

**Undo** brings the previous pipes back.

## Flow and checks

As soon as a pump with a curve is connected to the pool on both sides, the tab **Flow** shows the flow, velocity and loss of pressure of every pipe run, also for the dirty filter shortly before backwashing. This is an estimate with usual loss coefficients. Compare it with a pressure gauge or flow meter once everything is built.

The list **Problems** names, for example:

- collisions and too little free space for maintenance, with the parts involved and the missing millimetres,
- pipe clips whose pipe does not fit to the wall,
- missing ball valves and unions at devices,
- water that flows through a device in the wrong direction,
- an unusual order of the devices,
- UV lamps in which air stays or that are close to dosing or electrolysis,
- devices where the supports of the pool are,
- too fast water, or a flow outside the limits of a device.

A click on a line selects the place in the plan. Errors make the lists incomplete, hints do not.

## Cutting and shopping

![Shopping list](images/purchase.en.png)

- **Shopping list:** all parts with quantity, article number, supplier, price and link. Devices count when you have entered a price for them. Shipping is not included. The program does not order anything.
- **Cutting list:** every piece of pipe with its number, length and place. Cut pieces marked "measure on site" last, when the rest of the pipe run is in place.
- **Pipe distribution:** which piece comes from which pipe, at the lowest price.
- **Deviations:** how far the tolerances of sawing and gluing can add up in a pipe run.
- **Slanted pipes:** only if there are any, with way, slope and how the elbow is turned.
- **Water flow** and **Checks:** the results as tables.

The assumptions about sawing and gluing are on the left. Saw a few test pieces, measure them and enter your values. All lists can be saved as PDF, Excel or CSV.

**Fix the prices in this plan** saves the prices of today in the plan. Newer prices of the library then no longer change it. Without the tick, the prices of the library always apply.

## Drawings

The page **Drawings** creates A3 sheets as PDF: an overview, dimensioned views and an exploded view with parts list for every pipe run. The pipes carry the same numbers as in the cutting list. On request you also get the 3D model as STEP and SolidCraft files. This needs [SolidCraft](https://github.com/tangency-labs/solidcraft). Everything else works without SolidCraft.

## Library

![Library](images/library.en.png)

The library contains devices and parts. Every entry has its articles, prices, connections and dimensions with their source: from the shop, from a data sheet, measured, doubtful or estimated.

### Add to the project

**Add to the project** puts a part or device into your plan without installing it. The parts list shows it as "not installed yet", and it counts in the shopping list and the price. In the parts list you change the quantity and place devices in the room; Del takes the entry out. When you later insert the same part into a pipe run or place the device, the program uses the waiting piece first.

### Measured dimensions

Select a part, then **Enter measured dimensions**. Enter only what you have measured. The upper group decides the cut lengths. Your values apply to all plans on this computer.

### Own parts and other suppliers

Only parts of pvc-welt.de are included. If you buy a part elsewhere, add it yourself:

1. Select the same kind of part in the library, then **Copy as own part**.
2. Enter supplier, article number, price and dimensions. State for every dimension where it comes from.
3. Tick **Use this part in all plans instead of …** if the program should use it in place of the included part. Its diameters and connections must be the same.

![Own part](images/own-part.en.png)

The shopping list is sorted by supplier. Single ball valves that are already in a plan keep their previous part. If the dimensions of an own part differ, the 3D view shows it simplified, without its bores. **Export** and **Import** pass own parts and devices on to others. After an import, plans only use a part once you set its tick.

### Own devices

**Copy as own device** makes a copy of a shipped device with your supplier and price. Own devices are at the top of the menu behind the plus sign on the page **Planning**. A device with a price counts in the shopping list. Leave the price empty when you already own it.

### New parts and devices with AI

An AI such as Claude can turn a data sheet into a complete entry, including the 3D model:

1. Click **New with AI**, then **Copy instructions**.
2. Paste the instructions into a chat and attach the data sheet, the dimension drawing and photos. Answer its questions.
3. Paste the answer into the window. The program checks it and shows the size and the connections. Compare them with the data sheet.
4. Click **Add to the library** and compare the 3D view with a photo.

An AI can misread dimensions. Measure the connections before you cut pipes. AnWa-Pipe sends nothing here; what you paste into the chat goes to its provider.

### Update prices

**Update prices** reads the prices from the product pages of the parts. It takes about half a minute. Then you see all changes and choose which ones to use. Unusually large differences are not ticked. If a price is not found, the previous one stays. This is the only function that uses the internet, and it only runs when you start it. It sends nothing about you or your plan.

## Planning with Claude

The settings show a command that adds AnWa-Pipe to Claude Code. After that Claude can read, change, compare, check and export plans. An example:

> "Create a plan for a room of 3 × 2 m with pump, filter and UV lamp at the back wall, and show me the cheapest variant."

Save your changes first, so that Claude sees them. If the plan is open in the program, the changes appear there at once and can be undone. What Claude reads from a plan is sent to Claude as part of the conversation.

### Skill for new parts and devices

The program comes with the skill `anwa-pipe-library` for Claude Code. It leads from the data sheet through dimensions with their source and the connections to the 3D model, and has AnWa-Pipe check the result. Copy the folder `Skills\anwa-pipe-library` from the program folder to `%USERPROFILE%\.claude\skills`. Then ask Claude, for example: "Add the pump of this data sheet to AnWa-Pipe." **Import** takes over the finished file.

## Files and settings

Plans are files with the extension `.anwapipe`. Save them wherever you like. Settings, own parts and devices, prices and measured dimensions are in `%LOCALAPPDATA%\AnWa-Pipe` and stay after updates and after uninstalling. Back up this folder together with your plans. A plan contains its devices, but no own parts: add those as an exported file if someone else should open the plan.

Change the language with the cog at the top right. The button beside it switches between the light theme, the dark theme and the theme of Windows. **About AnWa-Pipe** shows the version and the folders; **Copy** takes these details for a problem report.

## Troubleshooting

| Message or question | Solution |
|---|---|
| Windows warns about an unknown publisher during the installation | The setup is not signed. Download it only from the release page on GitHub and compare the SHA-256 checksum. |
| "No pipe fits into this section" | There is too little space between the fittings. Move the section or the device. |
| All lengths are "not confirmed" | Confirm the dimensions of the devices and measure the parts that the library marks as estimated or doubtful. |
| There is no flow | The pump needs a curve, and the circuit must be connected from the skimmer or floor drain to the inlet. |
| A plan reports an unknown part | The own part is missing on this computer. Import it. |
| A plan cannot be opened | It was saved with a newer version. Update AnWa-Pipe. |
