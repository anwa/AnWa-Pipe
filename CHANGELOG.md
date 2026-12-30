# Changelog

All user-visible changes of AnWa-Pipe.

## v1.4.3 (2026-12-30)

- Fixed: Numbers follow the language of the program, not the settings of Windows. With English texts the window "Lay pipes automatically" showed decimal commas.
- Fixed: Screen readers announce the entries of the selection boxes by their name.
- Fixed: The library shows "1 entry" for a single part.

## v1.4.2 (2026-12-29)

Turning devices freely:

- New: Devices turn in steps of 15° or by any angle around X, Y and Z. A device that is built into a wall or the floor turns around the axis across it. Pipe runs, checks, views, drawings and the SolidCraft export follow.
- New: Courses with elbows also lead to the slanted connections of a turned device.
- Changed: A click on nothing deselects a chosen connection in every view. In 3D it also deselects parts.
- New for Claude: `turn_device` turns a device by any angle.
- Known limit: Plans with freely turned devices cannot be opened with older versions.

## v1.4.1 (2026-12-29)

Joining, aligning and moving by hand:

- Changed: Choosing a second connection no longer lays a pipe run with elbows. If both connections are in one line, one straight pipe joins them. Otherwise nothing is laid; the program names the distance in every direction, and you choose what moves. Courses with elbows only appear after a click on "Propose courses".
- New: Two chosen fittings can be aligned. Ctrl+click chooses the second one.
- New: Devices, pipes, elbows, tees and valves are moved with the mouse in every view, also in 3D. All of them snap to guide lines, which every view shows.
- New: The drawing zooms with the wheel and moves with the right or middle mouse button.
- Changed: Chosen connections are large, magenta and numbered. In 3D they stay visible behind other parts.
- New for Claude: `align_connections` shows what keeps two connections from being aligned and moves what the user chooses.

## v1.4.0 (2026-12-29)

Free angles, clips at the wall, frame pools and devices of certain makers. It completes the milestones M13 and M14 that were introduced with v1.3.1 and v1.3.2:

- Fittings turn to any angle, and pipes can be slanted with exact cut lengths. A pipe clip pulls its pipe to the right distance from the wall.
- Frame pools in seven sizes, with their supports, water level and volume.
- A skimmer, heat pumps, UV lamps and a salt system of certain makers, with checks for their flow, place and order. Automatic laying reaches a heat pump outside the room through wall passages.
- Known limits: Some dimensions of these devices are estimated, so measure them at the device before cutting pipes. The program does not know where the single supports of a frame pool stand. As before, dimensions of the shop are not binding; measure samples before cutting pipes. Plans with slanted pipes, turned parts, fixed clips or a frame pool cannot be opened with older versions. The setup is not signed, so Windows shows an unknown publisher.

## v1.3.2 (2026-12-29)

Preview of the pool devices (milestone M14):

- New: Seven sizes of frame pools that stand on the ground, with the area of their supports and their water level. The program shows the volume of the water and how long the pump needs for it.
- New: AstralPool skimmer 11311, five heat pumps Silverline FI, four UV lamps (Pool Total Duplex and AquaForte Midi Power) and the Intex salt system QS1200. Their dimensions stay unconfirmed, because the manuals leave out some of them; the library names what is stated and what is estimated.
- New: Hints for a UV lamp whose outlet is lower than its inlet or does not point upwards, for a UV lamp close to dosing or electrolysis, and for devices where the supports of the pool are. A heat pump that gets too much water asks for a bypass.
- New: Automatic laying connects a device outside the room, for example a heat pump, through free wall passages. Its valves and its bypass are placed inside the room.
- Changed: The usual order of the devices now includes the heating, the electrodes and the dosing point. The outlet of the UV placeholder points upwards.
- Fixed: Drawings of large plans were refused because of too many triangles. Their overview is drawn with lines instead of shaded.
- New for Claude: `set_pool` takes the size of a frame pool, its supports and the water level.
- Plans with a frame pool cannot be opened with older versions.

## v1.3.1 (2026-12-29)

Preview of free angles and clips (milestone M13):

- New: Elbows, tees and parts in a pipe turn around their pipe in steps of 15° or to any angle. Everything up to the open end turns along, and a connected branch gets a new course.
- New: Pipes can be slanted, with exact cut lengths, flow, checks and dimensions in the drawings. The list "Slanted pipes" names their way, their slope and how the elbow is turned.
- New: When two connections are offset in two directions, a course with one slanted pipe is among the proposals. A single 45° elbow can be attached by hand.
- New: A pipe clip can be screwed to a wall, the floor or the ceiling, and pulls its pipe to the right distance. If devices hold the pipe, the program asks which one should move.
- Changed: Warnings about collisions, missing room and parts outside the room name the parts, the cause and the missing millimetres.
- New for Claude: The tools `turn_piece` and `fix_clip`; `attach_part` takes any angle.
- Automatic laying keeps all pipes parallel to the walls. Plans with slanted pipes, turned parts or fixed clips cannot be opened with older versions.

## v1.3.0 (2026-12-28)

Building pipe runs by hand, part by part. It completes milestone M12 that was introduced with v1.2.1:

- A click on a green connection lists only the parts that fit to it, and the pipe run grows at its free end.
- Every pipe and fitting can be selected, changed and removed one by one. Connections in one line are joined by a pipe of the right length.
- Claude can build and change pipe runs in the same way.
- Known limits: Parts are turned in steps of 90°, and a pipe only runs diagonally between two 45° elbows. As before, dimensions of the shop are not binding; measure samples before cutting pipes. Plans with open ends cannot be opened with older versions. The setup is not signed, so Windows shows an unknown publisher.

## v1.2.1 (2026-12-28)

Preview of building by hand (milestone M12):

- New: A click on a green connection lists the parts that fit to it. Pipe runs are built part by part, with open ends and open branches that are reported as problems until they are connected or closed.
- New: A new pipe is 50 cm long. Its length can be changed while the run has an open end, and adjusts itself when two connections in one line are joined.
- New: A click on a pipe or fitting selects this one part. It can be moved, exchanged for a part with the same connections, or removed.
- Changed: Every part can be deleted, also elbows, tees, adapters and pipes. Pipes in one line are joined, others get an open end. Only couplings between two stock pipes still follow from the length.
- New for Claude: The tools `attach_part`, `list_pieces`, `remove_pieces`, `update_part` and `set_pipe_length`; `connect` also joins open ends.
- Plans with open ends cannot be opened with older versions.

## v1.2.0 (2026-12-28)

A library with devices and parts that you can extend from data sheets. It completes milestone M11 that was introduced with v1.1.1:

- Devices are in the library beside the parts, with precise connections, sources, supplier, price and a 3D model.
- Parts and devices can be added to the project before they are installed, and count in the shopping list and the price.
- Claude or another AI turns a data sheet into a new part or device, and the program checks the result.
- Known limits: There is no part for a 2 inch male thread; the program reports it until you add an own one. An AI can misread a data sheet, so compare every dimension. As before, dimensions of the shop are not binding; measure samples before cutting pipes. Plans that use the new functions cannot be opened with older versions. The setup is not signed, so Windows shows an unknown publisher.

## v1.1.1 (2026-12-28)

Preview of the library (milestone M11):

- New: The page "Library" shows devices beside the parts, with their connections, sources and 3D view. Own devices have a supplier and a price and are offered first when you add a device to a plan.
- New: "Add to the project" puts a part or device into the plan before it is installed. It counts in the parts list, the shopping list and the price, and is used first when the part is installed.
- New: Connections are described precisely: glue socket or spigot, female or male thread with its size, socket depth and included union. Spigots and male threads get the right coupling or adapter.
- New: Devices can have a 3D model made of several bodies. It is used in the 3D view, the collision check and the drawings.
- New: "New with AI" gives instructions for Claude or another AI that turns a data sheet into a part or device, and checks the answer. Claude Code can use the skill `anwa-pipe-library`, which comes with the program.
- Changed: Devices with a price count in the shopping list. Export and import cover own devices.
- Plans that use the new functions cannot be opened with older versions.

## v1.1.0 (2026-12-28)

Aligning devices, choosing between pipe runs and editing the parts list. It completes milestone M10 that was introduced with v1.0.1 and v1.0.2:

- A new pipe run starts as a preview with several courses.
- Devices snap to guide lines, and the program asks which device to move so that two connections are aligned.
- Parts are chosen, highlighted and removed in the parts list.
- Moving a device no longer pushes elbows into each other.
- The title bar has buttons for the theme and for information about the program.
- Known limits: Pipes, elbows, tees and adapters follow from the course and cannot be removed one by one. As before, dimensions of the shop are not binding; measure samples before cutting pipes. The setup is not signed, so Windows shows an unknown publisher.

## v1.0.2 (2026-12-28)

- New: A button in the title bar switches between the light theme, the dark theme and the theme of Windows.
- New: The window "About AnWa-Pipe" shows version, build, runtime and folders, and copies them for a problem report.

## v1.0.1 (2026-12-28)

Preview of aligning devices and editing the parts list (milestone M10):

- New: A new pipe run starts as a preview with up to six courses. You accept one, choose another or cancel.
- New: Guide lines while dragging a device. Its connections snap in when they are aligned with other connections or pipes.
- New: Two connections can be aligned in every direction. The program asks which device to move, and names small offsets that cost extra elbows, also when it lays pipes automatically. No device moves without your choice.
- New: Several parts can be chosen in the parts list with Ctrl and Shift. They are highlighted in the 3D view and in the drawing, equal parts can be listed one by one, and Del removes inserted parts and joins their pipes. Glue and cleaner are marked as consumables.
- New: X-ray view of the pipes inside devices and fittings.
- New: Claude can ask for small offsets in a plan.
- Changed: The properties of another device or pipe run begin at the top of the page.
- Fixed: Moving a device or a section could push elbows into each other. The pipe run now gets a new course, and a section stops where the fittings still fit. Places that remain too short are red.
- Known limits: Elbows, tees and adapters follow from the course and cannot be removed one by one.

## v1.0.0 (2026-12-28)

First complete version, also for other users. It completes own parts, price updates and the manual (milestone M9) that were introduced with v0.8.1:

- Parts of other suppliers are added as own parts, and all plans can use them instead of the included ones.
- Prices are updated from the product pages of the shop when you start it, or fixed in a plan.
- A manual in German and English comes with the program (F1).
- Known limits: only 50 mm pipes and hoses, and only parts of pvc-welt.de are included. Price updates were tested with that shop only. Some dimensions of parts and devices are assumptions; the program marks the lengths that depend on them. Measure samples before cutting pipes. The flow is an estimate and the checks do not replace a specialist. The setup is not signed, so Windows shows an unknown publisher.
- Plans with fixed prices cannot be opened with versions before 0.8.1.

## v0.8.1 (2026-12-28)

Preview of the functions for other users (milestone M9):

- New: Own parts. Copy a library part, enter supplier, article number, price and dimensions, and let all plans use it instead of the included one. The shopping list names the supplier of every part. Own parts can be exported and imported.
- New: Update prices from the product pages of the shop. The program shows all differences first and marks unusual ones. It only connects to the internet when you start this function.
- New: Prices can be fixed in a plan, so that newer prices no longer change it.
- New: Manual in German and English with pictures, opened with F1 or the question mark in the title bar.
- Changed: Claude sees own parts, their suppliers and the updated prices.
- Fixed: The options of the shopping list react to assistive technology, not only to the mouse.
- Known limits: Only parts of pvc-welt.de are included. An own part keeps the type and the connections of the part it was copied from. If its dimensions differ, the 3D view shows it without its bores.
- Plans with fixed prices cannot be opened with older versions.

## v0.8.0 (2026-12-28)

First version that lays the pipes by itself. It completes automatic routing, variants and the connection to Claude (milestone M8) that were introduced with v0.7.1:

- All pipes of the circuit are laid with one click, also through the wall passages to the pool, around devices, other pipes, doors and the space for maintenance, with ball valves and bypasses on request.
- Several variants are compared by price, glued joints, flow and hints, with a 3D preview and the current plan.
- An MCP server lets Claude read, change, compare, check and export plans. An open plan shows these changes at once.
- Known limits: only 50 mm pipes and hoses, and exactly one pump. The devices stay where you put them. In very narrow rooms a valve can be missing or pipes can be too close; the variant and the checks name it. The MCP server has not been used in a longer planning session with Claude yet. The flow is an estimate and the checks do not replace a specialist; measure samples before cutting pipes.

## v0.7.1 (2026-12-28)

Preview of automatic routing, variants and the connection to Claude (milestone M8):

- New: "Lay pipes automatically" connects skimmers, floor drains, pump, filter, treatment devices and inlets, also through the wall passages to the pool. It keeps away from devices, other pipes, doors and the space for maintenance, and adds ball valves and bypasses on request. Existing pipe runs can be kept.
- New: Several variants are compared by price, glued joints, flow and hints, with a 3D preview and the current plan. Undo brings the previous pipes back.
- New: An MCP server lets Claude read, change, compare, check and export plans. The command that connects it is in the settings. All lengths, prices and article numbers come from AnWa-Pipe.
- New: An open plan shows changes that Claude or another program saves, as a step that can be undone, and asks first when you have unsaved changes.
- Known limits: The devices stay where you put them, and exactly one pump is supported. In very narrow rooms a pipe run or a valve can be missing; the variant then names it. The flow is an estimate, as before. The server is only tested with Claude's protocol, not yet in a longer planning session.

## v0.7.0 (2026-12-28)

First version that checks a plan. It completes water flow and checks (milestone M7) that were introduced with v0.6.1:

- The operating point of the pump and the flow, velocity and loss of head of every pipe run, also shortly before backwashing.
- Hints for collisions, free space for maintenance, shut-off valves and unions, direction and order of the devices, and too fast water.
- Ready-made modules for ball valves, a bypass, an electrode holder with dosing point, and the pipes to all free inlets, skimmers or drains.
- The tables "Water flow" and "Checks" in the lists and their exports.
- Known limits: only 50 mm pipes and hoses. The flow is an estimate: losses of skimmer, inlets, UV clarifier and electrolysis cell are not counted, and the Kv value of the filter is estimated. Partly closed valves, backwashing, the suction head of the pump and the distances of pipe clips are not checked. The checks do not replace a specialist; measure samples before cutting pipes.
- Plans with device functions, pump curves, free space or closed valves cannot be opened with versions before 0.6.1.

## v0.6.1 (2026-12-28)

Preview of water flow and checks (milestone M7):

- New: The tab "Flow" shows the operating point of the pump and the flow, velocity and loss of head of every pipe run, also shortly before backwashing. Arrows in the drawing show the direction of the water.
- New: Devices have a function, a pump curve or a Kv value, limits for the flow and a free space for maintenance. Ball valves can be open or closed.
- New: Hints for collisions between pipes, valves and devices, for too little free space, missing shut-off valves and unions, water that flows backwards, an unusual order of the devices, too fast water and flow limits of devices. Notes name high points that collect air and low points that keep water.
- New: Ready-made modules add ball valves at a device, a bypass with three ball valves, an electrode holder with dosing point, and the pipes to all free inlets, skimmers or drains.
- New: The lists and their exports contain the tables "Water flow" and "Checks".
- Fixed: In the example room, the UV clarifier and the electrolysis cell were connected backwards.
- Known limits: The flow is an estimate. Losses of skimmer, inlets, UV clarifier and electrolysis cell are not known and not counted, and the Kv value of the filter is estimated. Partly closed valves and backwashing are not calculated.
- Devices in plans of older versions have no function yet; choose it in the properties to calculate the flow.
- Plans with these new values cannot be opened with older versions.

## v0.6.0 (2026-12-28)

First version for the whole plant. It completes the pool side (milestone M6) that was introduced with v0.5.1:

- A rectangular or round pool beside the room, with skimmer, inlets and floor drains in its walls and floor, and wall passages into the room.
- Pipe runs of flexible hose with bend radius, glued or clamped ends, a cutting reserve and the rolls of the shop.
- Two 45° elbows instead of one 90° elbow, and a diagonal pipe for small offsets.
- Four more drawing sheets for the room with the pool and the pool side.
- Known limits: only 50 mm pipes and hoses, no hydraulic calculation, no check for collisions between pipes. Skimmer, inlets and floor drains are placeholders, and the insertion depth of the clamps is not confirmed; measure samples before cutting. The hint about a single floor drain does not replace a check by a specialist.
- Plans with a pool, hose or 45° elbows cannot be opened with versions before 0.5.1.

## v0.5.1 (2026-12-28)

Preview of the pool side (milestone M6):

- New: A plan can have a rectangular or round pool beside the room. Skimmer, inlets and floor drains sit in its walls and its floor and move with it; wall passages connect both sides of a room wall. A second example shows a complete plant.
- New: Pipe runs can be flexible hose with a bend radius. Corners become bends, small offsets an S-bend. The ends are glued or clamped, and the clamps and short pipes they need are added automatically.
- New: A corner can have two 45° elbows instead of one 90° elbow, and a small offset can become one diagonal pipe.
- New: Hose pieces are in the cutting list with a reserve of 100 mm and are distributed over the rolls of the shop. The shopping list contains clamps and the gel cement for glued hose.
- New: With a pool, the drawings have four more sheets: the room with the pool and three dimensioned views of the pool side.
- New: A hint appears if only one floor drain is connected, and if a pipe runs through a wall or the pool.
- Changed: The thickness of the room walls can be set. It is 240 mm by default; the drawings used 60 mm before.
- Plans with a pool, hose or 45° elbows cannot be opened with older versions.

## v0.5.0 (2026-12-28)

First version with drawings of your own plans. It completes the drawings (milestone M5) that were introduced with v0.4.1:

- A complete set of A3 drawings as PDF: an overview, dimensioned views of the devices and pipes, and an exploded view with parts list for every pipe run, on several sheets if it is long.
- The 3D model of the room as STEP and SolidCraft file.
- Known limits: drawings need SolidCraft, devices are simplified, and on crowded sheets a text or leader can cross a line. Only 50 mm pipes and 90° elbows, no check for collisions between pipes. Lengths that depend on unconfirmed dimensions are marked in the parts lists; measure samples before cutting pipes.

## v0.4.1 (2026-12-28)

Preview of the drawings (milestone M5):

- New: The page "Drawings" creates a complete set of A3 drawings of your own plan as PDF: an overview, the devices with their dimensions, the pipes in the floor plan and from the front and the right with their distances from the walls and the floor, and an exploded view with parts list for every pipe run.
- New: Long pipe runs are spread over several sheets. Position numbers are placed so that they do not overlap, and pipes carry the numbers of the cutting list.
- New: The 3D model of the room with all devices and pipes can be saved as STEP and SolidCraft file.
- Removed: The page with the fixed example pipe run.
- Drawings need SolidCraft. A plan with errors gets no drawings.

## v0.4.0 (2026-12-28)

First version for buying and building. It completes cutting and purchasing (milestone M4) that was introduced with v0.3.2:

- A shopping list with prices and shop links, a cutting list with the place of every piece, and the distribution over the pipe lengths of the shop at the lowest price, as PDF, Excel file or CSV.
- The possible deviation of every pipe run, with marks on the pieces to measure on site before they are cut.
- Measured dimensions of the own parts replace the values of the shop.
- Known limits: only 50 mm pipes and 90° elbows, no check for collisions between pipes, no drawings of your own plans. Prices are those of 2026-12-28. The assumptions about sawing, gluing and unconfirmed dimensions have not been tested with real parts; measure samples before cutting pipes.

## v0.3.2 (2026-12-28)

Preview of cutting and purchasing (milestone M4):

- New: The page "Cutting and shopping" shows a shopping list with prices, article numbers and shop links, a cutting list with the place of every piece, and the distribution of the pieces over 1 m, 2 m and 5 m pipes at the lowest price, including saw cuts and minimum orders.
- New: For every pipe run the possible deviation is calculated, and the pieces that should be measured on site before they are cut are marked. The assumptions about sawing and gluing can be changed.
- New: The lists can be saved as PDF and Excel file, a single table also as CSV.
- New: Measured dimensions of the own parts can be entered in the parts library. They replace the values of the shop in all calculations.
- New: Pipes that are longer than the pipes of the shop are joined with couplings.

## v0.3.1 (2026-12-28)

- New: Two real devices, the pump Speck BADU Magic II 6 with the dimensions of its data sheet and the OKU Bali filter 400 with its 6-way valve. The example room uses them. The height of the filter tank is estimated, so the filter stays marked as not confirmed.
- New: The socket depth of a device connection can be entered. While it is empty, 31 mm are assumed and the cut length counts as unconfirmed.

## v0.3.0 (2026-12-28)

First public release. It completes the planning of the technical room (milestone M3) that was introduced with v0.2.3:

- A room with doors, openings and adjustable placeholder devices, shown in 3D, as a floor plan and from two sides.
- Pipe runs with a proposed course, automatic elbows, tees and thread adapters, and a cut length for every pipe.
- Known limits: only 50 mm pipes, no check for collisions between pipes, no prices or cutting list for your own plans. Dimensions of devices and some fittings are assumptions; measure samples before cutting pipes.

## v0.2.3 (2026-12-28)

- New: Planning page for the technical room with 3D view, floor plan and views from the front and the right. A room with doors and openings, and placeholder devices (pump, filter, UV lamp, electrolysis cell, wall passage, free space) with adjustable sizes and connections.
- New: Pipe runs. Two clicks on connections, or on a connection and a pipe, propose a course; sections are moved with the mouse or by number and can be led around something. Elbows, tees and thread adapters are placed automatically and every pipe has its cut length.
- New: Ball valves, check valves, unions and other parts are inserted into a pipe and moved along it.
- New: Problems are listed: sections that are too short, with the missing length, parts without room, overlapping devices, and pipes outside the room or through a device.
- New: Parts list of the plan, undo and redo, and plan files (`.anwapipe`). An example room opens at the start.
- Changed: AnWa-Pipe is published under the MIT License instead of the GPL.

## v0.2.2 (2026-12-28)

- Fixed: Started at the end of the setup, the window opened behind the setup and other windows. It now comes to the front.

## v0.2.1 (2026-12-28)

- New: Installer for Windows (MSI) with a German setup wizard and a Start menu entry. .NET does not need to be installed.
- New: Application icon.

## v0.2.0 (2026-12-28)

- New: Parts library with 26 parts in 3D, with search, categories, articles, prices, shop links, connections and dimensions. Doubtful and estimated dimensions are marked, and a warning appears when one of them decides a cut length.
- New: Settings for language and theme, applied without a restart. They replace the start option `--language`.
- Changed: The pipe run of the technical proof is now a separate example page.
- Fixed: The 3D view used only part of its width when the window was wide.

## v0.1.0 (2026-12-28)

- New: Technical proof with a fixed pipe run in 3D, its parts list with cut lengths, a warning for unconfirmed dimensions, and an exploded drawing with position numbers as PDF, SolidCraft design and STEP. German and English, light and dark theme.
