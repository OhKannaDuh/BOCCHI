# 4.4.0.0

### New
- BOCCHI now travels with MappingTheRealm, which picks the quickest way there, aethernet shards included. This covers Illegal Mode, Treasure Hunt, Carrot Hunt, Mob Farmer, knowledge crystals, raising party members and the "go to" buttons
- MappingTheRealm (latest version) is now required and Lifestream is no longer needed
- "Save report" (in the Logs window, the title bar or `/bocchi report`) saves a zip with your settings and the logs from BOCCHI, MappingTheRealm, vnavmesh and your combat plugin. Attach it when you report a problem; it replaces copying the logs

### Changes
- Mounting and sprinting follow your MappingTheRealm settings, so BOCCHI's own mount and sprint settings are gone. Hunts still travel on foot while Ninja Hide is needed
- "Stop after return and teleport" is now "Stop after Return": BOCCHI uses Return to get closer to the next FATE or CE, then stops so you can walk and fight yourself
- Jumping when stuck is always on
- The teleport-only button next to activities is gone: the go-to button and `/bocchi tp` travel all the way, using shards when quicker
- FATEs, Critical Encounters and pot spots: BOCCHI stops on ground it can actually reach, not on the other side of a wall
- The "Rebuild path map" button and the path map status are gone, as they're no longer needed
- Settings: the Movement and Combat movement pages are gone; their settings are now under Illegal Mode → General

### Fixes
- Carrot Hunt in South Horn no longer teleports back and forth near Stonemarsh: it walks up to the carrot
