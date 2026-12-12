# TheWayNorth — Scene Map

Authored route topology and scene lists; cave/forest scene order is randomized. Yellow notes describe area features. Both routes merge at **10 — Loggers' Rest**. Numbers indicate route position, starting at 0—not unique location IDs.

- **0–5:** Sawmill → Canyon1 → Canyon2 → Canyon3 → Canyon4 → CanyonFork, always in this order.
- **6–9:** Cave1–4 or Forest1–4, each appearing once in shuffled order. Labels below illustrate slots, not a guaranteed scene order. Each path owns a scene list and a **Randomize Order** checkbox in `TwnConfig`; adding a scene extends that path. Orders resolve once per run and persist across reloads.
- **Branches:** configured in `TwnConfig.Branches` with stable ID, fork exit ID, path and initial unlock. Cave starts open; forest starts locked. `TwnBranchGate` optionally mirrors a branch's saved unlock into scene blockers/visuals. Clearing event remains TBD; call `UnlockBranch("forest")` (or the gate's `Unlock()`). Unlocking never rerolls scenes; every branch rejoins LoggersRest.
- **10:** one shared `LoggersRest` scene/state. Its return entrance follows the most recent arrival branch.
- Scene renames: old Canyon4 is now Cave2; old Proto1 is now Canyon4. Cave3/4, Forest1–4 and LoggersRest currently duplicate the Proto1 template.

Runtime/configuration ownership and verification: [TWN system map](../Assets/Scripts/TheWayNorth/README.md).

```mermaid
flowchart TD
    sawmill["0 — Sawmill"]
    subgraph canyonGroup[" "]
        direction LR
        canyon1["1 — Canyon1"]
        canyonNote["Canyon features<br/>Small amount of wet wood and rocks"]:::note
    end
    canyon2["2 — Canyon2"]
    canyon3["3 — Canyon3"]
    canyon4["4 — Canyon4"]
    fork["5 — CanyonFork<br/>Maron's first appearance<br/>She can return you to Sawmill"]
    subgraph caveGroup[" "]
        direction LR
        cave1["6 — Cave1"]
        caveNote["Cave features<br/>Small rocks<br/>Possible gems, ores, or minerals"]:::note
    end
    cave2["7 — Cave2"]
    cave3["8 — Cave3"]
    cave4["9 — Cave4"]
    subgraph forestGroup[" "]
        direction LR
        forest1["6 — Forest1"]
        forestNote["Forest features<br/>Initially blocked (so Patrick didn't find this)<br/>Will be cleared by some TBD event<br/>Lots of wood and forageables"]:::note
    end
    forest2["7 — Forest2"]
    forest3["8 — Forest3"]
    forest4["9 — Forest4"]
    loggersRest["10 — Loggers' Rest"]

    sawmill --> canyon1 --> canyon2 --> canyon3 --> canyon4 --> fork
    fork --> cave1 --> cave2 --> cave3 --> cave4 --> loggersRest
    fork --> forest1 --> forest2 --> forest3 --> forest4 --> loggersRest

    classDef note fill:#fff4b8,stroke:#c5a642,color:#332b00,stroke-dasharray:4 3
    style canyonGroup fill:transparent,stroke:transparent
    style caveGroup fill:transparent,stroke:transparent
    style forestGroup fill:transparent,stroke:transparent
```
