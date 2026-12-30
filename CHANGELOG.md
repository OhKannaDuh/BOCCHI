# 5.1.0.3

Needs the newest version of MappingTheRealm.

### Travel
- MappingTheRealm now decides when Return is faster, based on the real route instead of a rough distance
- Trips now always use MappingTheRealm's default travel settings, so what you turned off or limited there no longer stops them. They use the mount roulette

### Settings
- "Stop after Return" is gone. If you had it on, Illegal Mode now also does the travel and the fighting for you
- A plugin that is turned off now has an Enable button under Dependencies, instead of one that opens the plugin installer

### Fixed
- You no longer stay stuck at an Aethernet shard with its window open, which could stop Illegal Mode and Treasure Hunt for hours
- Trips to FATEs and Critical Encounters are no longer cancelled when MappingTheRealm uses Return
- Treasure Hunt no longer runs back and forth near a coffer it can only just see
- Pot chest farming now stops after your first chest when second-chance pot chests are turned off
- Mob Farmer now waits for Treasure Sight's cooldown and holds the next pull until it is cast, instead of swapping jobs for nothing
- When Illegal Mode pauses because you travel to a survey point, it now gives that as the reason
