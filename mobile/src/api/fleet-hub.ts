import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import { useSession } from '@/auth/session';

import { API_URL } from './client';

/** Real-time connection to the backend's FleetHub (car positions, rental status). */
export function createFleetHub() {
  return new HubConnectionBuilder()
    .withUrl(`${API_URL}/hubs/fleet`, {
      accessTokenFactory: () => useSession.getState().accessToken ?? '',
    })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();
}
