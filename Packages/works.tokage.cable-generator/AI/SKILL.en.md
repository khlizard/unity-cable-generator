---
name: procedural-cable-generator
description: Make cable meshes from C# scripts with the Unity editor extension "Procedural Cable Generator" (TokageWorks). Use it when asked to connect equipment with cables, run a power cable along the floor, or wrap a cable around a mic stand in a VRChat world or any Unity scene; when writing code that uses CableAutoRouter or CableConnection; and when rebuilding cables after equipment has moved.
---

# Using Procedural Cable Generator from scripts

A Unity editor extension that makes meshes of cables resting on floors and desks (Unity 2022.3, editor only). People use its window (`Tools > TokageWorks > Cable Generator`), and the same work can be asked for from C#. The entry points are `TokageWorks.CableAutoRouter` and `TokageWorks.CableConnection`.

One cable is one `CableConnection`: where it starts, where it ends, and which preset. Hand it over and the tool shapes the cable, settles it with gravity, saves the mesh as an asset and puts it in the scene.

This is the English version of `SKILL.md`. The window and its log lines are in English when the language (bottom of the window's first screen) is English or Unity itself is not in Japanese; the manual is in Japanese.

## Steps

1. Look at the scene. Collect the hierarchy paths of the equipment and of the ports (markers placed at sockets).
2. Write an array of `CableConnection` and pass it to `CableAutoRouter.ConnectAllReport`.
3. Read the returned `Report`. Fix failures and notices, then pass it again.
4. Save the scene.

## Running code in Unity

Put the script in a folder named `Editor` (for example `Assets/Editor/WireBooth.cs`). It is editor-only code, so it breaks the build anywhere else.

| Situation | How to run |
|---|---|
| A person has the project open in Unity | Make it a static method with `[MenuItem("Tools/Wire Booth")]` and ask the person to click the menu. If you have a tool that runs code in Unity (MCP and the like), call it with that |
| The project is not open | `Unity.exe -batchmode -quit -projectPath <project> -executeMethod WireBooth.Run -logFile <log>`. Open the scene in the method and save at the end (example below). Report results with `Debug.Log` |

Batch mode cannot run while the same project is open in Unity. Never close a Unity that a person has open without asking.

## Ports and hierarchy paths

A port is an empty object (a Transform only, no children) placed at a socket of the equipment. Its position is the center of the socket hole at the height of the equipment's surface, +Z is the direction the cable leaves the equipment, and +Y is the top of the connector.

- `fromPath` and `toPath` are hierarchy paths from the scene root (`Booth/Mixer/Port_Power`). When siblings share a name, add a 0-based number like `Name[1]`. Build paths with `CableAutoRouter.GetPath(transform)` instead of typing them.
- If the equipment has no port, make one first: `new GameObject("Port_Power")` as a child of the equipment, positioned and oriented as above. A name that starts with `Port` also shows up in the window's list.
- Writing the matching connector in the name, like `Port_Out [hdmi]`, lets the tool warn people when a cable with a different connector is plugged in. Names you can write: `rca`, `usb-a`, `usb-b`, `usb-c`, `xlr-male`, `xlr-female`, `phone`, `mini-plug`, `ac-plug`, `iec-c13`, `iec-c14`, `c-type-30a`, `dc-plug`, `hdmi`, `lan`, `speakon`, `dmx-male`, `dmx-female`, `bnc`, `vga`, `dvi`, `dsub25`, `centronics`.
- A cable remembers its ports by hierarchy path. Renaming or re-parenting a port afterwards breaks rebuilding (use `CableAutoRouter.RewritePathsReport` to rewrite the paths).

## Smallest example: connect two pieces of equipment

```csharp
using TokageWorks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WireBooth
{
    [MenuItem("Tools/Wire Booth")]
    public static void ConnectDevices()
    {
        var list = new[]
        {
            new CableConnection
            {
                name = "Rca_Player_Mixer",
                fromPath = "Booth/Player/Port_Out",
                toPath = "Booth/Mixer/Port_In1",
                preset = "rca",
                slack = 0.2f,
            },
            new CableConnection
            {
                name = "Pwr_Mixer",
                fromPath = "Booth/PowerStrip/Port_Outlet1",
                toPath = "Booth/Mixer/Port_Power",
                preset = "power-2p-iec",
            },
        };
        // Parent for the new cables (null puts them at the scene root)
        GameObject parent = GameObject.Find("Booth/Cables");
        CableAutoRouter.Report report = CableAutoRouter.ConnectAllReport(
            list, "Assets/CableGenerator/Cables", parent != null ? parent.transform : null, true);
        Log(report);
    }

    // Tell success from failure by the type, not by words in the text
    static bool Log(CableAutoRouter.Report report)
    {
        foreach (CableAutoRouter.Result r in report.results)
        {
            if (r.Failed) Debug.LogError(r.line);                               // nothing was made
            else if (!string.IsNullOrEmpty(r.message)) Debug.LogWarning(r.line); // made, with a notice
            else Debug.Log(r.line);
        }
        return report.Ok;
    }
}
```

The destination folder is created if it does not exist. When the last argument of `ConnectAllReport` is `true`, each cable rests on the cables made before it. The preset's start connector goes to `fromPath` and its end connector to `toPath` (with `power-2p-iec`, `fromPath` is the outlet and `toPath` is the equipment).

In batch mode, open the scene first and save at the end.

```csharp
    public static void RunInBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Booth.unity");
        ConnectDevices();
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
    }
```

## Fields of CableConnection

| Field | Meaning |
|---|---|
| `name` | Name of the cable (object and asset) |
| `fromPath`, `toPath` | Hierarchy paths of the start and end ports |
| `preset` | Preset id (table below). Empty gives an 8 mm cable without connectors |
| `slack` | Slack. 0.2 makes it 20 % longer than the route (default 0.2) |
| `length` | Length in meters. Wins over `slack`. Raised if too short, with a notice |
| `waypoints` | Points to pass (world space), in order from the `fromPath` side to the `toPath` side. No point is needed where the cable turns around an edge, such as going from a desk down to the floor (settling makes it follow the edge) |
| `waypointPinned` | `true` makes the cable always pass that point (pinned). Otherwise the point only guides the initial shape |
| `waypointPull` | 0 to 1. Above 0, the cable is pulled toward the point while settling (it lets go if weight or a desk wins) |
| `waypointFastener`, `waypointNormal` | `"Tape"` or `"Clip"` fastens the cable to a surface at that point. Give a point on the surface in `waypoints`. `waypointNormal` is the surface normal; without it the surface faces up (floor or desk) |
| `fastenInterval` | Above 0, fastens at this interval (m) between fastening points that lie in a straight line |
| `fastenTapeColor` | Tape color: `White`, `Black`, `Silver` |
| `wraps` | Wraps around poles (array of `CableWrapSpec`): `axisStart`, `axisEnd` (two points on the pole's axis), `rodRadius` (pole radius), `turns` (0 decides from the length; negative reverses), `jitter` (unevenness 0 to 1, default 0.3) |
| `bundleWithPath` | Hierarchy path of a saved cable to bundle with. Fastens next to that cable's fastening points. `waypoints` are not used |
| `startConnector`, `endConnector` | Connector overrides (list below) |
| `connectorColor` | Connector ring color: `Red`, `White`, `Yellow`, `Black` |
| `color` | Cable color: `Black`, `White`, `Gray`, `Red`, `Blue`, `Yellow`, `Green` |
| `tripleCord` | `true` makes a triple cord (yellow, white and red AV cable) |
| `useFromDirection`, `useToDirection` | Leave the port straight along its +Z (default true) |
| `diameter`, `seed` | Diameter override (m) and random seed (same seed, same shape) |

### Presets

| Id | What it is |
|---|---|
| `power-standard`, `power-heavy` | Power cable without connectors (standard / thick and stiff) |
| `power-2p-iec` | Equipment power cable (2-pin plug → IEC C13) |
| `iec-extension` | Power extension (IEC C14 → C13) |
| `extension-reel` | Extension cord (grounded 2-pin plug) |
| `mains-c30` | Mains feeder (C-type 30A, thick) |
| `dc-adapter`, `dc-adapter-angled` | AC adapter cord (DC plug on one end; straight / right-angle) |
| `ac-adapter-wall` | AC adapter (body that plugs into the outlet → DC plug) |
| `rca`, `av-rca` | RCA (single / three-color triple cord) |
| `xlr`, `mic-xlr-phone` | XLR (female → male) / microphone (XLR → phone) |
| `phone`, `mini-plug`, `speakon` | 6.3 mm phone / 3.5 mm mini plug / speakON (both ends) |
| `headphone-curl`, `guitar-curl` | Coiled cords (mini plug / phone) |
| `dmx`, `bnc` | DMX (5-pin) / BNC (coaxial) |
| `hdmi`, `vga`, `dvi` | Video cables (both ends) |
| `usb-a-b`, `usb-c`, `thin-usb-a-c`, `lan`, `printer` | USB, LAN, printer |
| `multicore` | Thick multicore cable (no connectors) |
| `neat`, `casual`, `gathered` | Lay styles only (neat / casual / excess gathered) |

### Connectors

`Rca`, `UsbA`, `UsbB`, `UsbC`, `XlrMale`, `XlrFemale`, `Xlr5Male`, `Xlr5Female`, `Phone`, `MiniPhone`, `MiniPhoneL`, `Speakon`, `Bnc`, `Hdmi`, `Vga`, `Dvi`, `DSub25`, `Centronics36`, `Rj45`, `AcPlug2P`, `AcPlug2PE`, `AcAdapter`, `IecC13`, `IecC14`, `CType30A`, `DcPlug`, `DcPlugL`, `None`

## Example: run power along the floor and fasten it

Fastening points take points on the surface. `Physics.Raycast` downward gives the floor height reliably.

```csharp
    [MenuItem("Tools/Wire Floor Power")]
    public static void FloorPower()
    {
        var c = new CableConnection
        {
            name = "Pwr_Floor",
            fromPath = "Room/WallOutlet/Port_Outlet1",
            toPath = "Booth/PowerStrip/Port_Cord",
            preset = "power-standard",
            // Down by the wall, then straight across the floor
            waypoints = new[] { OnFloor(0.2f, 3.0f), OnFloor(2.6f, 3.0f), OnFloor(2.6f, 1.2f) },
            waypointFastener = new[] { "Tape", "Tape", "Tape" },
            fastenInterval = 0.6f,
            fastenTapeColor = "Black",
        };
        Log(CableAutoRouter.ConnectAllReport(new[] { c }, "Assets/CableGenerator/Cables", null, true));
    }

    // The point on the floor right below (x, z)
    static Vector3 OnFloor(float x, float z)
    {
        RaycastHit hit;
        if (Physics.Raycast(new Vector3(x, 3f, z), Vector3.down, out hit, 10f)) return hit.point;
        return new Vector3(x, 0f, z);
    }
```

## Example: wrap around a mic stand

```csharp
    [MenuItem("Tools/Wire Mic Stand")]
    public static void MicStand()
    {
        Transform stand = GameObject.Find("Stage/MicStand/Pole").transform;
        var c = new CableConnection
        {
            name = "Mic_1",
            fromPath = "Stage/Mixer/Port_Mic1",
            toPath = "Stage/MicStand/Port_Mic",
            preset = "xlr",
            wraps = new[]
            {
                new CableWrapSpec
                {
                    // Two points on the pole's axis (its center, not its surface)
                    axisStart = stand.position + Vector3.up * 0.2f,
                    axisEnd = stand.position + Vector3.up * 1.3f,
                    rodRadius = 0.012f,
                },
            },
        };
        Log(CableAutoRouter.ConnectAllReport(new[] { c }, "Assets/CableGenerator/Cables", null, true));
    }
```

## Reading the result

| Look at | Meaning |
|---|---|
| `report.Ok` | No failures |
| `report.results[i]` | Result per cable, in the order given |
| `result.kind` | `Made`, `Rebuilt`, `Nudged` (only the ends moved), `Rewritten`, `Unchanged`, `Skipped`, `Failed`, `Held` (stopped because it needs confirmation) |
| `result.cable` | GameObject of the cable. null on failure |
| `result.line`, `result.message` | One-line text, and the reason or notice |

## Common failures

| What happens | Why, and the fix |
|---|---|
| "port not found" | The hierarchy path is wrong. Build it with `CableAutoRouter.GetPath(transform)`. Also check for an inactive parent |
| "preset not found" | Use an id from the table above |
| The cable falls through a desk or equipment (the notice names the object) | That object has no Collider. Add a cable collider (not included in builds) with `CableProxyCollider.Add(object, new CableSettings().collisionMask)`, then make the cable again |
| No fastening points are added | `fastenInterval` only fills between fastening points in a straight line on the same surface. The surface needs a Collider |
| A connector faces backwards or sinks into the equipment | The port's +Z does not point out of the equipment |
| A notice says the length was raised | `length` is shorter than the route. Remove `length` and let `slack` decide |
| "cable to bundle with not found" | `bundleWithPath` takes the hierarchy path of a saved cable (one made with this tool) |

## Afterwards

- After moving equipment, `CableAutoRouter.RegenerateUnderReport(parent, null)` rebuilds the cables under the parent to fit their ports. Thickness, connectors and color stay as made; only the route and length are decided again.
- Making a cable again with the same `name` makes a second cable, and its asset gets a number like `Name 1.asset` (the earlier asset is not overwritten). To redo, delete the earlier object and asset first.
- Only a `MeshFilter` and a `MeshRenderer` stay in the scene. Port paths and waypoints are kept in the saved asset (`CableData`). To inspect it, use `CableAssetBaker.TryFindAsset(cable, out CableData data)` and read `data.controlPoints` (fastening points have `fastener` other than `None`) or `data.settings.cableLength`.
- Where there are two sockets each, like left and right RCA, make two cables (`av-rca` is one cable with three connectors).
- A cable that a person opened and saved in the window is rebuilt from the shape saved there from then on.
- Details are in appendix D of `Manual/CableGenerator_Manual.md` in the package (Japanese).
