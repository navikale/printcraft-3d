# Built-in tools

What each tool can do, in detail. For the window, panels and shortcuts that they share, see [Using PrintCraft-3D](usage.md).

- [Drawer Organizer](#drawer-organizer)
- [Stackable Bins](#stackable-bins)
- [Canisters & Trays](#canisters--trays)
- [Hinged Boxes](#hinged-boxes)
- [Frames](#frames)
- [Tilt-Out Bins](#tilt-out-bins)
- [Brackets and Holders](#brackets-and-holders)
- [Electronics Cases](#electronics-cases)
- [Hose Adapters](#hose-adapters)
- [Woodworking Jigs](#woodworking-jigs)
- [Shape Tracer](#shape-tracer)
- [Mounting](#mounting)
- [Sample projects](#sample-projects)

## Drawer Organizer

- Set drawer interior width and depth, row and column counts, and a fixed bin gap.
- Add, delete, and merge side-by-side or stacked bins. Select a bin from the list or the top view.
- Drag bins in the top view, or by their handle in the 3D view; drag any edge or corner to resize. Edges line up with other bins, with the configured gap beside them, and with walls, and yellow lines show with what. Hold Ctrl to drag without snapping, press Esc to cancel. Typed sizes and positions are kept exactly.
- Give the drawer a shape: round, chamfered or notched corners, L, T, U, trapezoid, triangle, oval, custom points, or an outline from an SVG or DXF file. Bins are cut to the drawer's outline, or left out where they do not fit as a whole.
- **Resize the drawer**: bins beside the walls follow them and keep the clearance and gaps, while the others keep their size. If that would make a bin less than half or more than twice as large, all bins share the change.
- Mark blocked areas, such as screws and posts, that bins keep free with their own clearance.
- Give bins the same shapes, and also capsules, polygons, or the outline of the drawer walls. Each bin can have its own corner radius, and can be turned, mirrored, or kept in proportion.
- Reshape custom outlines in the top view: drag a point to move it, drag a small dot to add one, right-click a point to remove it.
- Shared-divider resizing adjusts a neighboring bin when exact dimensions are applied.
- Set wall and floor thickness, corner radius, drawer-side fit allowance, and lip direction (inside or outside) with a width and height on selected walls or all bins.
- Give bins a label shelf, a label holder with a printed insert, or letters printed separately. Labels follow curved walls, or are straight.
- **Inserts**: a loose block with any mix of round holes, slots, compartments and shapes of tools traced from a photo. Start from a layout with a picture, or add cells to a list, with ready sizes for batteries, coin cells, cards, pens and tools. The cells arrange themselves.
- **Lids**: a loose lid on the rim of any bin, with a pattern, text, holes or an opening. A ridge below it keeps it in place, with small ribs for a press fit if wanted. Lids of rectangular bins can turn on a hinge at any side, which stays within the bin. Snap ridges or magnets at the other side, which stay within the bin too, keep them closed. Spring arms and levers stand out from the bin, so they need 6 to 8 mm between it and its neighbor or the drawer.
- **Flip lids and hooks**: a lid can also lie between the walls of a rectangular bin and turn on two printed pins: a push on its front opens it, and its heavier back closes it. Hooks at the back hang a bin over the wall of the drawer or over any other edge. Pins of hinges, flip lids and levers and loose hooks are exported with the bin. Bins with nothing behind them can also be mounted on a wall, as stackable bins can.
- **Dividers** in columns and rows. Each one can also be moved, or added at any position.
- **Joint - sides**: rails and slots, slots with a loose key, magnets, screws, or clips over the rims keep neighboring bins together. Their places are found automatically. Rails can click at the end of their way. Only clips need bins of equal height. Magnets can also go into the walls that face the drawer. They sit in blocks on the inside, or in a **flat wall** that is as thick as you set along its whole length.
- **Base rings**: a separate ring around the bottom of every bin, for a second color or a soft foot.
- Review a 3D view or a top-down layout, then export one bin as binary STL, the complete multi-object project as 3MF, or a ZIP print kit with individual STL files and an assembly guide.
- Save and reopen `.scproj` project files (JSON format).

The watertight mesh follows the outline of each bin, with a lip transition confined to the selected top walls. A curved or slanted wall of a shaped bin gets the lip of the side it faces most. Older project lip settings are migrated to the inside/outside modes when opened. Review exported files in a slicer before printing, especially where a fit is important.

## Stackable Bins

For bins that stand on each other. All bins of a stack share one outside size; each has its own height and features.

- **Stacking**: a foot with a 45° slope centers each bin in the rim below. Foot height and clearance are adjustable. The rim can have an outside lip.
- **Extended front**: open over the full width, with side walls that slope down to a low front wall. The front can lean out beyond the bin above, so parts stay in reach when stacked.
- **Stepped stacks**: each bin is deeper than the one above, with the backs flush. The front of every bin, with its lid, stays free. The step adapts to the lids or can be set.
- **Openings** in any wall: open, sloped and finger notches through the rim, windows, hand holds and round holes. Fins that support the upper edge while printing are optional.
- **Lids**: flat, or stackable with a rim that carries the next bin; either can have vent holes. A flat lid can also close an extended front, or end behind it, or turn on a hinge at the back, front, left or right, with snap ridges, spring arms, levers or magnets at the other side to keep it closed.
- **Flip lid**: a lid for the top bin that lies between its walls and turns on two printed pins, with a word such as PUSH on the half that is pushed. The place of the pins and their diameter can be set. With the pins a little in front of the middle, the heavier back closes it by itself.
- **Mounting on a wall**: keyholes for screws, magnets in the back, or a plate for countersunk screws, either vertical, with the plate above the back, or horizontal, with plates at both sides. They stand out further than the rim and the lid, small pads further down keep the bin upright, and nothing needs supports. A lid with its hinge at the back opens in front of the wall: the mounting goes below the hinge.
- **Hooks at the back** hang a bin over the edge of a panel, a shelf or a larger box: one to four, with their width, thickness, length, spacing and the thickness of the edge. Loose hooks slide into holders from below and are printed lying, without supports. Fixed ones are printed with the bin and need supports. Sleeves of drawers have none, because they are printed standing on their back.
- **Pins** for hinges and levers are parts of the model, printed lying. Pieces of 1.75 mm filament fit too.
- **Fronts** are set for each bin: closed, open, or open with a hinged lid of its own thickness and holes. Hinged lids close an extended front, turn on pins in the side walls, and open below the bin above. Bumps on the walls hold them open.
- **Latches** lock the bin or lid above, on two facing sides: spring arms, swing levers on a printed pin, ears with a pin or padlock, or hidden snap ridges.
- **Labels**: a holder with a separately printed insert, or raised text on the wall. The letters can also be printed separately, lying flat, to be glued on: that saves supports and changes of filament. A wide label goes around the rounded corners, unless it is set to be straight. Without a text, they show the name of the bin.
- **Wall patterns** that stand out from the walls, the same as those of canisters: all around with the corners and an extended front, on the flat sides, or only at the front and the back. They leave room for latches, labels and openings.
- **Perforation** of walls and floor with round, honeycomb, diamond or slot holes. Holes keep clear of openings, labels, latches and partitions.
- **What is inside** is one choice: empty, fixed dividers in columns and rows, adjustable dividers that slide into slots, or a loose block. All tools have the same choice. Crossing dividers are notched to fit into each other.
- Fixed partitions spread over the new inside when the bins are resized. Loose blocks always keep their distance to the walls.
- **Supports and ramp**: ribs on the outside of the walls, and a front ramp for small parts.
- **Drawers**: instead of bins, a stack can be made of drawers, each in a rounded sleeve. Sleeves hold on to each other with rails, rails that click, loose keys, magnets in flat tops, spring arms, or just ridges that keep them in place. Drawers have a ribbed or smooth front with a knob or a notch, a label and partitions. They pull out freely, or open **all the way** on a carriage: the whole inside comes out in front of the sleeve, stops there, and stays held without tipping.
- **Knobs** for drawers and for bins with a closed front: ball, mushroom, round button, bar, cup, handle, a hole for a finger in the middle, or a hole for a bought knob, in any size. On a bin, they move out of the way of labels, openings and latches.
- **Joint - stacked** is the same list for bins and drawers. Those that cannot work are greyed out and say why: bins stand in the rim of the one below, so only latches hold them, while sleeves have flat tops for rails, keys and magnets.
- **Fold-out toolbox**: a base with two trays that swing out on links to the front and to the back and stay level. Half a handle on each tray keeps the box closed. The links turn on M4 screws. The handle can be a plate, an arch, one for each hand, or ears for a strap, and the base can have a bar, an arch or a grip with finger hollows screwed to each side, all in any size. The lids of the trays snap on, have latches at both sides (spring arms or levers; those inside are set into the wall), or turn on hinges at the outer side.
- **Joint - sides**: stacks and drawers are joined at their left and right sides by a rail and a slot, a rail that clicks, slots with a loose key, or magnets. All tools offer the same joints. Magnets sit in raised pads, or in a **flat wall**: the whole side gets as thick as you set, and at least as thick as the magnets need.
- **Base ring** around the foot of the lowest bin, for a second color or a soft foot.
- **Inserts**: a loose block with any mix of round holes, slots, compartments and shapes of tools traced from a photo. Start from a layout with a picture, or add cells to a list, with ready sizes for batteries, coin cells, cards, pens and tools. The cells arrange themselves.
- Presets for bins and whole stacks, each with a picture before it is picked, undo, capacity, estimated material, and notes about features that do not fit or parts too large for the printer.
- Views of the stack, of its parts pulled apart, and of the print layout. Export everything as 3MF, the selected bin as STL, or a ZIP print kit with a list of parts. Projects are saved as `.scstack` files (JSON format).

Meshes consist of closed solids that reach into each other, which slicers join. Latches and dividers depend on the printer's accuracy, so print a small bin first to check the clearance.

## Canisters & Trays

For jars that close and stack with one kind of joint, and for open containers and trays.

- **Shapes**: round, rectangles, polygons from 3 to 12 sides with rounded corners, fluted and oval, with straight, barrel or waisted walls. Shapes other than round can twist on their way up.
- **Joint - stacked** for both lids and stacking: threads with any pitch and number of starts, twist-locks with a click, snap-on and slide-on. Neck width, neck height, depth and clearance are adjustable. Snap-on and slide-on necks can have the outline of the body.
- **Resizing** in the 3D view: drag the knobs on the selected canister and the lid. The exploded view has knobs for the neck too. Esc cancels.
- **Arrangement**: canisters that stand in each other with one lid, separate jars, each with a lid of its own design, or open containers.
- **Open containers**, such as trays, pen holders and desk organizers: the rim can slope down to the front, and the walls can lean forward. A lid lies on a level rim, or turns on a hinge at any side of a rectangle (at the back also above a mounting, where a high lid turns at its upper edge), with snap ridges, spring arms, levers or magnets at the other side to keep it closed. They hold fixed or loose dividers, an inner bin with its own dividers and a lid that can turn on a hinge and latch, a round insert with a middle tube, or a loose insert.
- **Hooks at the back** and **flip lids** on two pins, as for stackable bins. Round containers get one hook. A flip lid needs straight walls and an empty inside.
- **Mounted containers** have a tab that slides under a mattress, or hang on a wall with keyholes, magnets, or a plate for screws, vertical or horizontal. Closed canisters and round ones can have keyholes and magnets too. Plates need a flat back, and the vertical one an open container without a lid.
- **Joint - sides**: a rail and a slot, a rail that clicks, slots with a loose key, or magnets join neighboring jars or containers. On rectangular ones, magnets can sit in a flat wall.
- **Inserts**: a loose block with any mix of round holes, slots, compartments and shapes of tools traced from a photo. Start from a layout with a picture, or add cells to a list, with ready sizes for batteries, coin cells, cards, pens and tools. The cells arrange themselves.
- **Feet** under open containers are separate parts for another color. They hold on with pegs, or with screws from the inside, which also fit bought feet.
- **Wall patterns**, cut in or raised: diamond knurl, upright and spiral ribs, round reeds, planks, chevrons, scales, rings, waves, honeycomb, bumps, bricks, basket weave, interlocking Y shapes, leather grain and slanted bars. They go all around, or stay on the front and the back. Round or hexagonal **holes** go through the wall.
- **Lids** with the outline of the body or one of their own, a grip (hollows, knurled panels, ribs, knurl), a top pattern, engraved text, shaker holes or an opening for tissues, and room for a soft seal. The lid of a jar or of the top canister can turn on a hinge at any side instead, with the same latches as open containers, on all shapes but fluted ones. The canister then has a level rim without a neck. A **deep lid** has space inside, and goes on with the walls and the pattern of the body, as in the ready-made pocket case.
- **Soft edges**: the bottom, and the top of deep lids, can be rounded. Rectangles can have fully round ends.
- **Labels** are raised, cut into the wall, a separate plate in a holder, or block letters over the whole front. Raised and block letters can be printed separately, lying flat. They can be moved, and read from the bottom up. Labels follow the shape of the wall, also those with a separate plate. A straight label is flat instead: its plate is printed lying, and raised or cut letters get a flat pad.
- Base rings for a second color, also on open containers, ready-made sets with pictures, capacity and estimated material.
- Export as 3MF, STL or a ZIP print kit. Projects are saved as `.sccan` files (JSON format).

Canisters that stand in others need supports under their floor while printing. A separate floor disc avoids that. Print a low canister with a lid first to check the clearance.

## Hinged Boxes

For boxes with a hinged lid that close tightly.

- **Box**: inside size, base and lid height, corner radius, walls, bevel, ribs, one or two hinges at any side, and a label on the front: raised, as a separate plate that can go around the corners, or with letters printed separately. A project can hold several boxes.
- **Lid**: its height, thickness, top and edge, and a groove for a printed or bought gasket with a ridge in the lid. One or two latches at the side opposite the hinges keep it closed: levers that turn on a screw and snap over another, spring arms, snap ridges, magnets, or none. Hinges and levers turn on screws of 2 to 6 mm; the lengths to buy are listed. Printed pins with heads can take the place of the screws.
- **Mounting**: hooks at the back of the base, below its rim, between or beside the hinges, latches and ribs. Keyholes, magnets, or horizontal plates for screws hold the box on a wall, and so do pegs and French cleats. With the hinges at the back, they move to the upper edge of the lid then, on arms of the base, so the lid opens in front of the wall.
- **Joint - sides**: the bases of neighboring boxes are joined by a rail and a slot, a rail that clicks, slots with a loose key, or magnets, which can sit in a flat wall.
- **Wall patterns** that stand out from the base and the lid and go on across the seam: all around with the corners, on the flat sides, or only at the front and the back.
- **Base ring** around the bottom, for a second color or as a soft bumper.
- **Inserts**: dividers printed with the base, or the same loose block with holes, slots, compartments and traced shapes as in the other tools.
- Open, closed and print views, knobs to resize in the 3D view, ready-made sets with pictures, and export as 3MF, STL or a ZIP print kit. Projects are saved as `.scbox` files (JSON format).

Base, lid and latches print without supports. Print the gasket in TPU.

## Frames

For frames around photos, clocks, mirrors, signs, displays, canvases and more.

- **Size and shape**: rectangle, round or oval, polygon with 3 to 12 sides, arch or heart. The size is that of what goes into the frame, with a list of usual sizes for photos, paper, instant photos, cards and records. A button turns a frame on its side.
- **Front**: face width, depth, lip, corner radius, and a profile: flat, sloped to either side, round, hollow, steps or a classic molding. The patterns of the other tools can stand out from it, and a text goes on the lower side, printed with it or separately.
- **Inside**: a picture, mirror or display, a clock with a printed dial, a sign with raised text, cloth or mesh in a clamping ring, a stretched canvas in a floating frame, or nothing, for a surround of a switch. Glass and a mat with one or many windows go in front of a picture, and a spacer makes room for things that are not flat.
- **Back**: a printed plate or ring, or one cut from cardboard. Snap ridges or turning buttons on screws hold it. There can be room behind it for a movement or electronics, and a way out for a cable.
- **Mount**: two keyholes, a pocket for a nail, magnets, or a stand that fits the lower edge of any shape and leans back as far as you set.
- **Pieces**: frames that are too large for the printer are divided, with keys in pockets at the back that hold the pieces together. The same keys join rectangular frames side by side.
- Assembled, exploded and print views, knobs to resize in the 3D view, ready-made sets with pictures, a list of what to buy or cut in its size, and export as 3MF, STL or a ZIP print kit. Projects are saved as `.scframe` files (JSON format).

Flat frames are printed on their face. Others are printed on their back, with a slope under the lip. No part needs supports.

## Tilt-Out Bins

For cabinets with bins that tilt out at the front. The cabinets lock onto each other, side by side and in stacks.

- **Joint - stacked**: units on each other are held by rails, rails that click, loose keys, magnets, spring arms, or just ridges. Heights add up exactly, and a unit can stand on others of another size.
- **Joint - sides**: a rail and a slot, a rail that clicks, slots with a loose key, or magnets, also in a flat wall. A high unit can be joined to several low ones beside it. The ends of the row can have joints for further units, or stay plain.
- **Bin**: it tilts by 10 to 60 degrees and stops at the lintel by itself. Its sides are as high as they can be on the way. Compartments and a scoop at the front help with small parts.
- **Hinge and latch**: studs that hook into slots, so the bin lifts out, or printed pins or M3 screws that are sunk into the sides. Its weight, snap ridges, magnets or a turning lock keep it closed.
- **Look**: a studded grip in another color or one of the knobs of the stackable bins, slanted bars or any other pattern on the front and in sunken panels at the sides, and a top with the finishes of the lids of other tools.
- **Labels** as inserts or raised text, and the **mountings** of the other tools: hooks, keyholes, magnets and screw plates.
- Open, closed, exploded and print views, knobs to resize in the 3D view, ready-made sets with pictures, and export as 3MF, STL or a ZIP print kit. Projects are saved as `.sctilt` files (JSON format).

Cabinets are printed on their backs, so nothing has to be bridged. With a mounting at the back they stand, and their ceiling is a bridge across the whole width, which the app tells in a note. No part needs supports, except fixed hooks.

## Brackets and Holders

For brackets and holders of all sorts, and for what mounts them. **Holder** says what a bracket holds, and **Mounting** what holds the bracket.

- **Boards and shelves**: angles of 45 to 135 degrees with ribs, flat plates (straight, corner, T, cross), corners for three sides, offset brackets, and channels for the edge of a board.
- **Pipes, rods and tools**: clips that snap on, clamps in two halves, saddles, sockets for rods, rings, hooks and bars with magnets.
- **Cables and electronics**: cable clips in a row, bases for cable ties, cradles for power supplies, posts for circuit boards, and angles with an opening for a switch or a keystone jack.
- **Cabinets**: shelf pins, French cleats, and an angle with a magnet that catches a door.
- **Machines**: angles for NEMA 14, 17 and 23 motors and for ball bearings.
- **Mountings**: all those of the other tools, and also screws through the plate (countersunk or flat, with slots to adjust), a clip for a DIN rail of 35 mm, screws into the slot of an aluminum profile, a clamp for the edge of a table, and cable ties around a pole.
- Every bracket has a way to be printed without supports, which the print view shows. A mounting that does not go with it is greyed out with the reason. Only fixed hooks on a bracket that is printed standing need supports, which a note tells.
- The plate grows if the holder or the screws need more room. The app lists the screws, nuts, magnets and bearings to buy.
- 43 ready-made brackets with pictures, several brackets with copies in one project, knobs to resize in the 3D view, and export as 3MF, STL or a ZIP print kit. Projects are saved as `.scbracket` files (JSON format).

## Electronics Cases

For a circuit board with its connectors. **Board** says what goes into the case, **Openings** has the connectors, **Case** the walls and the lid, and **Mounting** what holds the case.

- **Known boards**: Raspberry Pi 5, 4 B, 3 B+, Zero 2 W and Pico, Arduino UNO R3, Mega 2560 and Nano, and the ESP32-DevKitC V4. **Choose a board** sets the size, the holes and the openings, and keeps the walls, the lid and the mounting. The measures of the Raspberry Pi 3 to 5 and Zero, the Arduino UNO and the ESP32 kit are from the drawings of their makers; those of the Pico, Mega and Nano are approximate. Boards differ, so measure yours before you print.
- **Your own board**: any size, with up to 12 holes at any place.
- **Openings**: USB, HDMI, Ethernet, audio, power, memory cards, buttons, lights, switches, cables and keystone jacks at any side or in the lid, with room for the plug. Move one with its knobs in the 3D view. The case leaves room for connectors that stand out, so the board goes in from above.
- **What holds the board**: posts with screws or threaded inserts, posts with pins, or clips for boards without holes.
- **Lid**: with or without a hinge, closed by the same ridges, latches and magnets as in the other tools, or by screws in the corners. It has the same patterns, texts and openings.
- **Air**: round or hexagonal holes in the walls, the floor and the lid, and a fan of 25 to 80 mm on the lid.
- **Mountings**: all those of the other tools, and also a clip for a DIN rail of 35 mm, ears at the floor and keyholes in the floor.
- The view **Open** shows the board in its place. 18 ready-made cases, several cases in one project, and export as 3MF, STL or a ZIP print kit. Projects are saved as `.sccase` files (JSON format).

Only for low voltage, such as from USB or a battery. Do not put mains voltage into a printed case.

## Hose Adapters

Joins a hose, a pipe or a machine to another. An adapter has a lower and an upper end, and a part between them.

- **Ends**: a sleeve over a pipe, a tube into a hose, barbs for soft hoses, an outside or inside thread, a flange with screws, or an open end such as a nozzle or a funnel. Each goes with every other.
- **Shapes**: round, oval or rectangular, also different ones at both ends.
- **Type what you measured**: the outside of the pipe or the inside of the hose. Clearance and walls are added.
- **Steps** make one end for up to 6 sizes, and a **taper** lets it jam, as on vacuum cleaners.
- **Threads**: G 1/4, 3/8, 1/2, 3/4 and 1 for pipes and faucets, 3/4 in garden hoses of North America, bottles for soft drinks (PCO 1881), and own ones with pitch, depth and starts. Inside threads have a grip.
- **Flanges**: round or square, with screws where you need them, such as for fans and machines.
- **Bends** up to 90 degrees. Those of more than 45 degrees need supports, which a note tells.
- Slopes between the ends are at most 45 degrees. The part between them gets longer where that needs it, so adapters print standing and without supports.
- The view **In use** shows pieces of the pipes and hoses. 20 ready-made adapters, several adapters in one project, and export as 3MF, STL or a ZIP print kit. Projects are saved as `.scadapter` files (JSON format).

Not for gas, hot exhaust, drinking water or anything under pressure.

## Woodworking Jigs

Guides for the drill, the router and the saw. Measures are taken from the edges of the board.

- **Drill guides**: one hole or a grid, straight or leaning up to 45 degrees, for the drill itself or for metal sleeves.
- **Shelf pins**: a row of holes, such as 32 mm apart. An index pin goes through the first hole into the last one that was drilled, to go on with the row.
- **Dowel joints**: edge to edge, at a corner or as a T. One guide goes over the end of a board, and the other on the face of its neighbor, with the same distances.
- **Handles, knobs and hinges**: one or two holes for handles, the middle and the screws of hinge cups, and mounting plates, also mirrored for the other side of a door.
- **Router templates**: rectangle, circle, slot, polygon or the rounded corner of a board, with an opening, to go around, or both for an inlay. Type the size of the cut, the bit, and the guide bushing or bearing. The template is worked out from them.
- **Setup blocks**: stairs and spacers for heights and gaps, and wedges for angles.
- **Pocket holes**: a slope that guides a trim router, with a stop where the pocket ends. The screw leaves the end of the board in its middle. The text above the preview tells how far the bit stands out.
- **Holders for panels**: go over the edges of panels at a corner, a T or a cross, with a window to see the joint, and levers that clamp. At a corner or a T, a drill guide leads the drill through one panel into the middle of the next.
- **Metal parts**: type the hole and the length of threaded inserts or inserts for shelf pins, and the outside and the length of drill sleeves. The holes and the stop on the drill are worked out from them.
- **Spacers for drawer fronts**: clips that keep the same gap between fronts.
- **Clamping squares and blocks**: for corners of 30 to 150 degrees, as a square with an opening for clamps, or as two blocks for one clamp across the corner.
- **Radius gauge**: wings for the end of a caliper. The depth rod then measures the radius of a curve that bulges out. Type the measures of the caliper, and print the test piece first.
- **On the board**: stops at the front edge or at a corner, and notches that show the middle of each hole.
- **Labels** with the sizes are cut into the surface, in millimeters or as fractions of an inch.
- **Pieces**: plates that are too long for the printer are cut between the holes, and joined with rails, rails that click, keys or magnets.
- **Fit**: one value for the project makes printed holes wider, and a test piece with the same hole shows whether it is right. The text above the preview tells where the stop on the drill goes, and which sleeves to buy.
- 40 ready-made jigs, several jigs in one project, and export as 3MF, STL or a ZIP print kit. **Paper templates** are SVG files in true size. Projects are saved as `.scjig` files (JSON format).

Jigs print without supports. Try each on scrap wood, clamp it, and replace it when it is worn.

## Shape Tracer

Turns a photo of your tools into cutouts of their shape, for the inserts of the tools for bins, boxes, drawers and canisters.

- **Photo**: lay tools on white US Letter, A4 or other paper, take a photo from above with all four corners in view, and open, drop or paste it. The app finds the paper, takes out the tilt of the camera, and measures by the size of the paper. A magnifier helps to move the corners by hand.
- **True size**: thick tools look larger in a photo, since they are closer to the camera. The app works out where the camera was from the photo, and corrects each tool, which is taken to be as high as the box. A tool whose edge was changed by hand keeps its size when the height of the box changes.
- **Clean shapes**: shadows are left out, and outlines get straight lines and smooth curves instead of the jagged edge of the photo. Tools that are the same on both sides become symmetric; round and rectangular ones become exact circles and rectangles. Paint with a brush, or edit the edge, to correct what was found.
- **Finger grabs**: a bar across the tool, round grabs and scoops, each with its own size and depth. Every tool gets one to begin with. Drag them on the photo.
- **Fit**: **All cutouts** under **Box** has one tool clearance, corner radius and bevel for all of them, and one **Wall** that stays everywhere: between cutouts, to the edge of the box, and where one is cut back for another. Each tool has a depth, pegs in the holes of tools, and pockets that are added by hand. **Arrange** above the layout puts cutouts in rows or as they lie on the paper, or drag them.
- **Combine cutouts**: draw rectangles, circles, slots, hexagons, triangles, L-shapes, or finished shapes from the library or a file. When a cutout is put over another, the app asks whether to merge both, or to cut back one of them so a wall stays between them. The answer is kept when they are moved again, and can be changed under **Tool**.
- **Filled areas**: a shape can also stay filled instead of being cut out. Draw one with **Add a shape**, **Filled area**, or choose under **Tool**, **Shape** whether the area of any shape is cut out, filled as large as the shape, or filled with the tool clearance. The material stays there in every cutout that it lies over, for example as an island or a divider. It goes along with its cutout, and can be moved, resized and turned by itself.
- **Straight strokes and walls**: hold Shift while painting or erasing to go straight to the mouse. The line snaps to level, upright and the direction of the selected tool, unless Ctrl is held. Erasing across a cutout puts a wall there, as wide as the brush, and both sides stay. On a photo, a tool whose edge was not changed by hand is split into two tools instead.
- **Merge neighbors**: hold Shift and click another cutout in the layout, or pick **Merge with a neighbor** under **Tool**, to make both one tool. The app asks whether to open the wall between them, up to 30 mm wide, or to keep it. Merged tools move together and stay on one piece when the box is cut. **Separate** undoes it.
- **Printer and pieces**: set the size of the printer under **Box**. A box that is larger is cut between the tools, with the usual wall at both sides of each cut, and through a tool only if there is no other way. Or print it in one piece, with a piece for each tool, or cut it vertically and horizontally where you like: add cuts, drag the dashed lines in the layout, or enter their places. A cut goes through the whole box or only one piece. **Make room for the walls** moves tools apart where a cut leaves too little wall.
- **Joints between the pieces**: no joint, just cut with flat faces to lay side by side or glue, or rails, rails that click, keys or magnets. They are closed above, so they are not seen. **Pieces apart** in the 3D view shows them. The export has all pieces side by side, or each as its own STL in a ZIP with a print list.
- **The same tools everywhere**: **Add a shape**, **Paint**, **Erase**, **Edit edge**, **Straighten** and **Measure** are above the photo under Trace, above the layout, and in 3D. Added pockets are shown on the photo beside the tool that is next to them in the box, and can be moved there too.
- **Edit an edge**: with **Edit edge**, drag a straight edge, a corner or a curve. They snap to other corners of the tool, unless Ctrl is held. Shift and a drag pull a new corner out of an edge, and Delete takes one away. What was changed by hand stays when the photo is traced again; **Take the edge from the photo again** under **Tool** undoes it.
- **Uneven edges**: with **Straighten**, red dots mark small steps and bumps in straight edges, and round or slanted corners. A click makes them even or sharp. **Even out all edges** does so for all steps and bumps of a tool. Pockets that are cut back around the tool follow.
- **Straight lines**: pick **Straighten** above the view. Red lines show every place where an edge can go straight, along each bump and each whole side; click one to choose it. Or drag a line along a part of an edge, for example beside the neck of a hammer. The edge follows it between both ends. Dashed lines square to it show where its ends meet other edges. It snaps to level, upright and the outermost places of the edge, unless Ctrl is held. Click the line to delete it.
- **Corners beside a tool**: a drawn line can end anywhere beside the tool, at an orange dot. Drag the next line from there, and so on until the last one reaches the tool again. Both meet in a sharp corner, for example to square off the end of a handle or the head of a hammer. The order does not matter, and a click deletes all joined lines.
- **Floor**: set how thick the floor below the deepest pocket is under **Box**, or a height for the whole box.
- **Rotate** in the toolbar turns by 90°, with a choice of its own for each: the **photo** with all that was traced on it, the **box** with all tools and the caption, or only the selected **tool**. Each leaves the others as they are.
- **Caption**: letters along any edge of the block, raised or notched into it. Drag them around the edges in the layout or in 3D.
- **Work in 3D**: move and turn cutouts and resize added pockets and the bin right on the finished block. All sizes are written beside it, as in the 3D views of the other tools. Drag a size by its line or number to change it, in any tool; the end that is nearer moves. **Sizes** in the toolbar hides them in all tools.
- **Straight sides**: with **Straighten**, click beside a tool, for example at the head of a hammer. That side becomes one straight line with square corners. Another click undoes it. **Undo all straight lines** under **Tool** takes back all lines and sides at once.
- **Check the true size**: **Show on the photo** in the layout puts bin and cutouts over the photo in their true size. Drag the bin to where it ends on the paper. If the paper has other proportions than the chosen size, the app says so and corrects it with one click. **Measure** under Trace corrects sizes by any distance that is known.
- **Resize and line up**: drag the squares around an added pocket to resize it. While moving and resizing, edges snap to straight edges, ends and middles of cutouts nearby, also of turned ones. Ctrl turns that off, and Shift keeps proportions. While something is added or moved, a band around the others shows the **Wall** that is set under **Box**. Cutouts of any form snap to it, and the thinnest wall is written between both, in red if it is thinner than the least wall.
- **Fill the space**: double-click an edge of a cutout, in any view. It moves outwards until the usual wall is left to the next cutout or to the edge of the box. The clearance counts too.
- **Set the size of the bin** under **Box**, or drag its edges in the layout or in 3D. Cutouts that do not fit bring up a question: make the bin larger, trim them, or move them inside.
- When the bin is resized, rectangular pockets within 10 mm of an edge follow it and keep their distance. Traced tools and other pockets keep their true size, and move inside if they would reach beyond the bin.
- **Save cutouts** as one insert, which keeps the arrangement and the size of the bin, or each by itself.
- In the other tools, a cutout without enough room brings up a question too: make the box or bin larger, or trim the cutout.
- **Use in other tools**: add the cutouts to the shape library, all together or each tool by itself. Or save them as files, one for all or one for each tool. The Insert panel of the drawer organizer, bins, canisters and hinged boxes has **Load from a file** and **From the shape library** at its top. Loaded shapes go beside holes, slots and compartments, and can be turned, mirrored and repeated. Projects keep their own copy.
- Export the block as 3MF or STL, a thin test piece to try the fit, and the outlines as SVG in true size for cutting foam. Projects are saved as `.sctrace` files with their photo, and cutouts as `.sccut` files (both JSON format). Other tools can load both.

Print the test piece first. Glossy tools are found best in soft light, without a flash.

## Mounting

All tools with something to hang up share the same mountings: loose or fixed hooks, keyholes, magnets, screw plates, pegboards and French cleats.

**Pegboards** have their own choices:

| Board | Holes | Usual thickness |
| --- | --- | --- |
| Hardboard, 1/4 in | round, 6.35 mm, every 25.4 mm | 6 mm |
| Hardboard, 3/16 in | round, 4.8 mm, every 25.4 mm | 3.2 mm |
| IKEA SKÅDIS | slots, 5 × 15 mm, every 40 mm | 5 mm |
| Steel tool wall | square, 10 mm, every 38 mm | 1.5 mm |
| Other | any size and distance, round or not | as measured |

| Pegs | How they hold |
| --- | --- |
| Curled | Swing in from below and curl up behind the board. They suit every board. |
| Hooks | Pushed in and dropped, they grip down behind the board. They need holes that are 9 mm high. |
| Straight | Click in and stay when things are taken off. They need a board of 4.6 mm or more. |
| Bolts | Countersunk bolts with nuts, for heavy things. |

- **Rows of holes**: 1 to 4 for each part with pegs, as far as the back is high enough.
- **Lean**: tilts the bin forward by up to 45 degrees, so that you see into it.
- Parts with pegs are printed lying, so layers run along the pegs. Bins slide down onto them. Narrow brackets that are printed on their side have the pegs in one piece.
- Boards differ between makers. Measure how thick yours is, and print one part with pegs first.

## Sample projects

[`docs/samples`](samples) holds projects to open and change: a footed tray, pen holders, desk organizers, pencil cases, name boxes, a tissue box, a mounted container, a drawer tower, a fold-out toolbox, a battery and bit box, hinged boxes, battery cases, a photo collage, a wall clock, a display frame, four sets of tilt-out bins, six sets of brackets, four sets of cases, five sets of adapters and seven sets of jigs. Tests check that they stay printable.

