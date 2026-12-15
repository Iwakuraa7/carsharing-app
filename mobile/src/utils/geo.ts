export type LngLat = [longitude: number, latitude: number];

/** Centre of Bishkek (Ala-Too Square); used when the location permission is denied. */
export const BISHKEK_CENTER: LngLat = [74.6037, 42.8765];

const EARTH_RADIUS_M = 6_371_000;

/** Great-circle distance in metres. */
export function distanceMeters([lng1, lat1]: LngLat, [lng2, lat2]: LngLat): number {
  const toRad = (deg: number) => (deg * Math.PI) / 180;
  const dLat = toRad(lat2 - lat1);
  const dLng = toRad(lng2 - lng1);
  const a = Math.sin(dLat / 2) ** 2 + Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLng / 2) ** 2;
  return 2 * EARTH_RADIUS_M * Math.asin(Math.sqrt(a));
}

/** 850 -> "850 m", 1234 -> "1.2 km" */
export function formatDistance(meters: number): string {
  if (meters < 1000) return `${Math.round(meters / 10) * 10} m`;
  return `${(meters / 1000).toFixed(1)} km`;
}

/** Walking at ~5 km/h. */
export function walkingMinutes(meters: number): number {
  return Math.max(1, Math.round(meters / 83));
}
