import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import { API_URL, freshAccessToken } from './client';

/** Real-time connection to the backend's FleetHub (rental changes, the rented car's position, the map). */
export function createFleetHub() {
  return new HubConnectionBuilder()
    .withUrl(`${API_URL}/hubs/fleet`, {
      // Asked again on every (re)connect, so a long-open app reconnects with a fresh token.
      accessTokenFactory: async () => (await freshAccessToken()) ?? '',
    })
    .withAutomaticReconnect([0, 2_000, 5_000, 10_000, 30_000])
    .configureLogging(LogLevel.None)
    .build();
}
