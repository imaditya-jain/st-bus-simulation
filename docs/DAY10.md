# Day 10 — Shivshahi, Semi-fast, money, unlocks, save/load

Most of the bus, service and save system arrived on Day 7. Day 10 makes it correct, distinct and checkable.

## Your steps
1. Run menu **ST Bus Sim > 16. Check buses, fares and saves**. It needs no scene. The Console should end with `ALL CHECKS PASSED`. It prints, for every route x bus x service, the stops served, the fare and the timetable, and it tests saving (your own save is backed up and restored).
   The plan's example is checked: Shivshahi skips the village stop and charges ₹185 for Nagpur - Wardha (13 stages x 14.20), Lalpari ₹148, Shivneri ₹276.
2. Rebuild is **not** needed for the routes (nothing in the scenes changed).
3. Play it for real. Open `Boot`, then:
   - Finish a trip with Lalpari. You get ticket money, a bonus (one rupee per score point) and repairs (₹500 per crash); the wallet shows the total.
   - Tap **Shivshahi**: it asks you to tap again before buying (₹4,500). Once bought, choose it, start a trip: it does not stop at village stops, people pay ₹14.20 per 6 km stage, it is a little quicker and the cabin is quieter (AC).
   - Quit and start again: money, unlocked buses, your last bus, route, service and time of day, and the best score per route are all still there.
   - Settings > Reset all progress (two taps) wipes the save.
4. Report: does each bus feel different enough (top speed, pull-away, engine and wind noise)? Are the prices right (2,000 / 4,500 / 6,500 / 8,000 / 10,000) for how fast you earn? One Lalpari trip earns roughly ₹1,500 to ₹2,500.

## What changed
- **Bus types now differ**: top speed 95 to 115 km/h (Lalpari 0.90 of the base bus, Hirkani 1.00, Shivshahi 1.05, Shivai 1.00, Shayanyaan 1.00, Shivneri 1.10), pull-away (torque), and cabin noise (open windows 1.0; Hirkani 0.85, Shivshahi 0.60, Shivai 0.45, Shivneri 0.55). Shown on the menu card.
- **Money**: wallet = tickets + bonus - repairs, never below zero. The result screen shows the three parts and the wallet.
- **Buying**: locked buses need a second tap to buy.
- **Save**: version 2 save adds per-route best scores and stars, last route / service / time of day, passenger and ticket totals. Old (version 1) saves still load; a damaged save starts fresh.
- **Services**: Semi-fast and Non-stop skip village stops (checked on every route). Timetable allowance scales with the route distance.

## Known limits
- All buses still use the placeholder body, painted in their own colours; real models come later.
- Semi-fast and Non-stop are the same on these short routes (only city stands). A Non-stop food halt only makes sense on routes over about 200 km.
- Prices and bonus rates are first guesses. Tell me what feels too slow or too quick.
