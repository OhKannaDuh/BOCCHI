// Must match TreasurePathing.UnloadAltitudeMax; the lowest real spot is about -162.
export const MIN_VALID_WORLD_Y = -250;

// Both maps reach 1024 yalms from the centre; the highest spot is at 260.
const MAX_WORLD_XZ = 1024;
const MAX_WORLD_Y = 500;

export function isUnloadAltitude(y: number): boolean {
  return y < MIN_VALID_WORLD_Y;
}

export function isInsideZoneBox(x: number, y: number, z: number): boolean {
  return Math.abs(x) <= MAX_WORLD_XZ
    && Math.abs(z) <= MAX_WORLD_XZ
    && y >= MIN_VALID_WORLD_Y
    && y <= MAX_WORLD_Y;
}
