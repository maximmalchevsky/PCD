# PCD - Unity Project

Unity 6 (6000.6.1f1) project containing coursework and tasks:

- **Task 3**: Interactive 3D transformations, shapes, and lighting.
- **Task 4-5**: City environment, first-person character controller (WASD + mouse look, jump, sprint), multi-camera system with camera switching (`C` key / UI buttons).
- **Task 6-7**: Full urban traffic and pedestrian simulation:
  - Multi-lane road network with right-hand traffic and dedicated turning routes.
  - Traffic light system with automated phase cycles and stop lines.
  - Car agents with forward obstacle scanning, collision avoidance, and pedestrian yielding.
  - Pedestrian routes with sidewalk navigation, zebra crossings, and dynamic meme characters (Shrek, Steve, Capybara, Among Us, Dropout Bear, Tung Tung).
  - Train system with animated bullet train and station platforms.

## Controls
- **WASD / Arrows**: Move player in First-Person mode.
- **Mouse**: Look around (click game view to lock cursor, `Esc` to unlock).
- **Space**: Jump.
- **Left Shift**: Sprint.
- **C**: Switch active camera view (First-Person, Intersection, City Overview, Train Station).

## Construction site in task6_7

Press **5** for the construction camera and select the excavator, dump truck or bulldozer.
On foot, press **F** near a machine to enter. **X** or **Esc** exits.

- Aim the green marker at the soil bank and left-click to dig. With a loaded bucket, aim the yellow marker and use the mouse wheel to set the distance. Left-click to drop the soil there or right-click to load the truck. **V** switches the excavator view.
- Drive over the bank, excavation and new piles with **WASD**. The belts move independently when turning.
- In the bulldozer, hold **F** to lower the blade and drive into a pile. Hold **R** to raise the blade and leave the pile in place. The bulldozer model and textures come from the supplied DigitalTwins project.
- Park the truck with the centre of its lowered bed about six metres from the excavator pivot. Use **W/S** to drive forward or reverse and **A/D** to steer the front wheels. Press **V** to switch between the rear and side cameras. Hold **R** to tip and **F** to lower the bed.
- Stand behind the excavator and press **H** to open the lower service hatch. The removable `RearDiesel` prefab in `Assets/ServiceModule` uses the external engine assembly from the supplied DigitalTwins project (Practice1216). The fan and belt pulleys spin while the engine is running. The service lamp turns on when the hatch opens.
- To swap engines, assign another prefab to `ConstructionSiteBuilder.enginePrefab`. Its origin sits on the four pads, with local +Z towards the hatch. Keep the model within about 1.8 × 0.7 × 1.1 local units (width × height × depth).

### Interactive diesel cutaway

On camera **5**, inside the excavator or behind the service hatch, press **B**. Camera 5 also has clickable cutaway and ignition buttons. The cutaway uses the supplied Practice1216 meshes. City physics pauses during inspection. Ignition and throttle are shared with the excavator. Transmission settings and simulated pressure and temperature are local to the cutaway.

The first cab entry or first opening of the cutaway starts the engine automatically unless you have already used the ignition. **I** starts or stops the diesel from the cab, the rear service hatch, camera 5 or the cutaway. Leaving the cab keeps the engine running. Stopping the motor disables travel and hydraulic work until you restart it. For manual stick extension use **T**.

- Click a system name to isolate it. Toggle layers with **1–6** or their numbered buttons. **0** restores the full assembly. Drag with the left mouse button to orbit, right to pan and scroll to zoom inside.
- Press **8** for cylinder 1. The four stroke buttons pause the crank at intake, compression, expansion or exhaust. **Впрыск** and **Вспышка** jump to the injector close-up. Press **Space** to resume. **Форсунка** and **Цилиндр** toggle magnification without changing the crank angle. In slow motion this view slows from 1/32 to 1/256 near firing TDC. The spray, compression ignition and gas motion illustrate the cycle and follow the crank angle in either direction.
- Press **G** to inspect the gearbox. **Z / X** shift between neutral, reduction and direct drive. The first pair drives the layshaft at 14/22 of engine speed. The second pair gives an overall output of 14/22 × 16/20. The planetary carrier turns at 12/44 of gearbox output speed.
- Select **Гидронасос**. **Сбоку** shows the fixed cover aligned with the shaft. **Сверху** exposes the inner swashplate. Use **P** to change its tilt. Larger angles increase piston travel and oil flow at a given speed.
- Press **7** for the complete travel circuit. The pump follows the planetary carrier. The valve routes oil to the two travel motors, and each motor drives its own final reduction and track. Use the five on-screen travel controls to run forward, pivot, stop or reverse. **К редуктору** shows the right final drive close up. These controls demonstrate motion on the stationary cutaway. They leave the parked machine in place.
- Use **I** to stop or start, **N** to switch between 1/32 and normal speed, and **P** to change hydraulic load. Press **Space** to pause, then hold either horizontal arrow to turn the crank or click the 5° step button. **Esc** or **B** returns to the previous view.

The [articulated dump truck by tevy](https://tevy.dev/models/dump-truck) is distributed under CC0. The converted mesh, textures and prefab are in `Assets/Resources/Hauler`.

## Getting Started
Open the project in Unity 6000.6.1f1 or compatible version.
Main simulation scenes:
- `Assets/Scenes/task6_7.unity`
- `Assets/Scenes/task4_5.unity`
- `Assets/Scenes/task3.unity`
