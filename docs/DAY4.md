# Day 4 — passengers and tickets

## Your steps
1. Re-run **menu 5** (Day 3 stands was updated: stops now carry wait points), then **menu 6. Build Day 4 (passengers + tickets)**. Saves `Day4_Passengers.unity`.
2. Menu **ST Bus Sim > Test Fares**. The Console should say "All fare checks passed" (Nagpur to Wardha: Lalpari ₹148, Shivshahi ₹185, Shivneri ₹276).
3. Press Play. You start in Nagpur bay 2 at 07:30. Open the door (F or DOOR) and wait: waiting people walk to the door, climb in and sit, one per second. Each boarding adds their fare to the money counter.
4. Drive to the village stop (optional) and Wardha. Stop in a bay, door open: people going there get off and walk away, then new people board for the way back.
5. Mixamo (optional, makes people look real): download 6–8 characters (FBX, with skin) into `Assets/_Game/Models/Passengers/Characters/` and the animations (FBX, without skin) into `.../Animations/`, with file names containing `idle`, `walk`, `climb` (climbing stairs, in place) and `sit`. Then run **menu 6b**. Until then people are simple coloured figures.
6. Report: do passengers walk to the door and sit correctly, does the money match (check one passenger's fare in the log lines), any people stuck or floating?

## Rules built in
- Fare = `ceil(km / 6)` stages x rate, rounded half-up; child = half. Rates in `Assets/_Game/Resources/fares.json` (all six services from the plan, plus a `correction` per service for the long-route check before release).
- Waiting count = city size (Nagpur 10, Wardha 5, village 1) x time of day (peaks 06–10 and 16–20). Game clock: 1 real second = 1 game minute.
- Boarding only when the bus is stopped and the door is open; only to stops later in the current direction; only while seats are free ("Bus full").
- People still walking to the bus when it pulls away go back to wait.
- The terminal stop turns the trip round: people boarding at Wardha want Nagpur or the village.
- Ticket is issued when the person steps in; the fare uses the road distance between their two stops.

## Known limits (placeholder bus)
The placeholder bus is solid boxes, so people disappear into the door and appear when you use the cockpit camera. The real Lalpari model with an interior fixes this; set the door and seat numbers on `BusSeats` then.
