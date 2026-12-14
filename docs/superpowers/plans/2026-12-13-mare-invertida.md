# Maré Invertida Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Transform the island into a playable ocean arena for the entire lobby and provide an in-game solo preview.

**Architecture:** Extend the partial Arena class. The host decides roles, transitions, payouts and return, while clients construct the same level and composite the transition in local view space.

**Tech Stack:** C# 9, net472, Unity URP, FishNet, Harmony, BepInEx, DevBridge.

**Spec:** docs/superpowers/specs/2026-12-13-mare-invertida-design.md

## Global Constraints

Eight total seats, 24 m radius, 5 s countdown, 180 s limit, 4 s outside. Same scene. PT/EN. Preserve local edits and save data. Build using D:\tools\dotnet\dotnet.exe build src/ArquipelagoPerdido -c Release. All C# paths below relative to src/ArquipelagoPerdido.

---

### Task 1. Convés e arquibancada

- [ ] Test in Dev/DevBridge.Apostas.cs with `Ok(Arena.Ring && Arena.Seen.Radius == 24f, "convés 48 m");`. The portable ring fails this check.
- [ ] Create Content/Arena.Deck.cs with `private static GameObject BuildDeck(Vector3 center)` and `private static void DeckTick(float age)`, plus cleanup `private static void ClearDeck()`. Build Level colliders, circular planks, fair cover and spectator walkway at y=6, radius 30. Enclose with an inverted ocean and animated silhouette.
- [ ] Verify using `Physics.Raycast(c + Vector3.up * 3, Vector3.down, 4, GameInfo.LevelLayer)` and repeat at every slot. Capture views from both heights.

### Task 2. Abertura e ruptura

- [ ] Capture the current first-person start and end using DevBridge `shot antes 1280`. It lacks a transition.
- [ ] Create Content/Arena.Tide.cs. Expose `private static void TideTick()` and `private static void ClearTide()`. Use Seen.Phase, Seen.Origin, Seen.Center, Seen.EndsAt and the local player camera. Composite origin and destination with an advancing rim during Phase.Opening and cracks during Phase.Closing, including drops, hull and audio.
- [ ] Run `shot passagem 1280` at the midpoint before teleport. Verify both scenes and normal audio and camera on exit.

### Task 3. Servidor, menu e retorno

- [ ] Exercise `Arena.DevRequest("Preview");` while alone. The existing enum rejects the request. Update Dev/DevBridge.Apostas.cs for an empty lobby without terrain props.
- [ ] Edit Content/Arena.cs, Content/Arena.Client.cs and create Content/Arena.Domain.cs. Add serial and acknowledgement, `Phase.Preparing, Phase.Opening, Phase.Countdown, Phase.Fight, Phase.Preview, Phase.Closing`. Capture origins, broadcast phase timing, prepare all clients, transfer at end of opening, and return at end of closing. Tie menu and HUD to authoritative roles. Time out preparation and refund before clearing the roster. Guard payout once.
- [ ] Run preview → stands → deck → cancel. Verify `Ok(Arena.Seen.Phase == Arena.Phase.None && MoneyManager.Money == money0, "retorno grátis");`. Repeat in multiplayer including timeout, late join, leave and final payout.

### Task 4. Nocaute e proteção

- [ ] Test lethal damage, spectator damage and item input in DevBridge. Normal death creates a body. Assert `Ok(!p.Dying.DeadPlayer, "sem corpo");`.
- [ ] Create Content/Arena.Guards.cs to patch damage and gameplay interactions. Use `private static bool Shielded(Player p)` and `private static void Knockout(Player p)` in Arena.Domain.cs. Reject interference locally and on server, preserve ordinary play after teardown.
- [ ] Check 1v1 and 8 slots with spectator isolation, disconnection and restoration. Build Release, run in QA copy, inspect logs and screenshots, then back up deployed DLL and install verified assembly and supporting assets. Record what was tested and distinguish simulations from real clients.

