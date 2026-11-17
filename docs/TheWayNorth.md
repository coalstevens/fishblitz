# TheWayNorth — Scene Map

Numbered nodes are scenes; arrows show onward connections. Yellow notes describe area features. Both routes merge at **10 — Surveyor's Rest**. Numbers indicate route position, starting at 0.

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
    loggersRest["10 — Loggers's Rest"]

    sawmill --> canyon1 --> canyon2 --> canyon3 --> canyon4 --> fork
    fork --> cave1 --> cave2 --> cave3 --> cave4 --> loggersRest
    fork --> forest1 --> forest2 --> forest3 --> forest4 --> loggersRest

    classDef note fill:#fff4b8,stroke:#c5a642,color:#332b00,stroke-dasharray:4 3
    style canyonGroup fill:transparent,stroke:transparent
    style caveGroup fill:transparent,stroke:transparent
    style forestGroup fill:transparent,stroke:transparent
```
