# Alienware RAM fix

Two background programs in Alienware Command Center can quietly fill your RAM. On my laptop one of them reached **22.4 GB**. This adds one setting to each program so they clean up after themselves.

| Program | Most RAM before | Most RAM after |
|---|---|---|
| `AWPerformance.SCSubAgent.exe` | 22.4 GB | about 0.5 GB |
| `OCControl.Service.exe` | about 5 GB | about 0.15 GB |

Measured on one PC: an Alienware 16X Aurora (AC16251) with 48 GB of RAM and Command Center 6.14, idle and while gaming. If you try it on another model, please open an issue and say how it went.

> **New, 27 December 2026:** the two settings have been running on my PC since 26 December. The tool around them is newer: its file changes are tested, but I have not run its admin part (restarting the service, undo) for real yet. If you would rather wait, [add the lines by hand](#what-it-changes).

## Do you have this problem?

Double-click `Fix Alienware RAM.cmd`. Before it asks you anything, it shows the most RAM each program has used since it started. Check after the PC has been on for a few hours, because the RAM fills up and empties again. Task Manager can look fine at the moment you open it.

## Use it

1. Click **Code**, then **Download ZIP**, and extract the whole ZIP.
2. Close your games. Your fans go back to Dell's default for about 10 seconds.
3. Double-click `Fix Alienware RAM.cmd`, type `F`, press Enter, and say yes to the admin prompt.

To undo it, do the same and type `U`.

Windows may warn you because the file came from the internet. There is no ready-made `.exe` here: the `.cmd` builds [`fix.cs`](fix.cs) on your PC with the compiler that comes with Windows, so you can read everything before you run it.

A Command Center update will probably remove the settings. If the problem comes back, run it again.

## What it changes

Two of Dell's settings files, in `C:\Program Files\Alienware\Alienware Command Center\Subsystems\Performance\SubAgent\SCSubAgent\`. You can also add the lines by hand and restart your PC.

`AWPerformance.SCSubAgent.runtimeconfig.json`, first line inside `configProperties`:

```json
"System.GC.Gen0MaxBudget": 262144,
```

`OCControlService\OCControl.Service.exe.config`, after `</startup>`:

```xml
<runtime>
  <GCgen0size enabled="262144"/>
</runtime>
```

Then it restarts the `Dell TechHub` service, because the programs only read these files when they start. If they do not come back, it takes the change out again. Before the first change it saves a copy of each file next to it, ending in `.before-ram-fix`.

It leaves a file alone when it does not look the way it expects. The first setting only works on .NET 10 or newer, so with an older Command Center it tells you to update instead.

## Why it happens

Both programs are written in .NET and pass sensor readings to each other many times a second. Each reading leaves behind a tiny .NET object that holds on to a much bigger piece of memory outside .NET. .NET only counts the tiny objects, thinks there is hardly any garbage, and waits minutes before it cleans up. On my PC the RAM filled at about 43 MB per second in the meantime.

The settings make .NET clean up after every few hundred KB of new objects instead. In a small test program that makes the same kind of garbage, the peak went from 469 MB to 7 MB on .NET 10 and from 758 MB to 42 MB on .NET Framework, with no measurable extra CPU use.

Setting a hard memory limit (`System.GC.HeapHardLimit`) does not help, because the memory is outside what .NET counts.

## Tests

`"Fix Alienware RAM.cmd" test` checks the file changes on made-up files in memory. It touches nothing on your PC.

## Not from Dell

This is an unofficial fix, not made or approved by Dell or Alienware. It changes files in Program Files and comes with no warranty. See [LICENSE](LICENSE).
