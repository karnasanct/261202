# Game Design

[Game Vision v0.1](https://app.notion.com/p/429e0a98b17f810383d9e432255073d5) holds design decisions. The [R0 work order](https://app.notion.com/p/429e0a98b17f81289696e54064d27eb5) approves Unity and C#, URP, an engine-independent simulation core, and continuous 2D space for research.

R0.1 retains its bootstrap smoke scene. The approved R0.3 + R1 research scene starts paused and supports run, pause, resume, single-step, reset, and 1x/2x/5x speeds. The 2D viewer shows individual agents, bounds, selected ID and coordinates, time, ticks, population, speed, processing time, backlog, and the six most recent events. Applying population, dimensions, or seed restarts the world paused. Reset restores the active configuration at tick zero and 1x.

## SCRAPPED

- Fixed quarter-view as a project premise.
- Automatic carryover of the historical P1 quarter-view demo. See [archived task](archive/FIRST_TASK_legacy.md).

## Deferred

The research baseline uses the R0.2 placeholder decision policy. Cognition awaits the R2 work order. Save/load, needs, economy, navigation, networking, 3D gameplay, DOTS, and AI API integration remain deferred. Research settings carry no world canon.
