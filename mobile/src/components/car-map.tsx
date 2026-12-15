import {
  Camera,
  GeoJSONSource,
  Layer,
  Map,
  UserLocation,
  type CameraRef,
} from '@maplibre/maplibre-react-native';
import { useImperativeHandle, useMemo, useRef, type Ref } from 'react';
import { StyleSheet, useColorScheme } from 'react-native';

import type { Car, Zone } from '@/api/cars';
import { Colors } from '@/constants/theme';
import { distanceMeters, type LngLat } from '@/utils/geo';

/** Free OpenStreetMap vector tiles, no API key (https://openfreemap.org). Attribution is shown by the map. */
const MAP_STYLES = {
  light: 'https://tiles.openfreemap.org/styles/liberty',
  dark: 'https://tiles.openfreemap.org/styles/dark',
};

export interface CarMapHandle {
  flyTo(center: LngLat, zoom?: number): void;
}

export interface CarMapProps {
  ref?: Ref<CarMapHandle>;
  initialCenter: LngLat;
  cars: Car[];
  zones: Zone[];
  selectedCarId: string | null;
  showUserLocation: boolean;
  onSelectCar(id: string | null): void;
  /** Called after the user stops moving the map, with the radius that covers the visible area. */
  onRegionChange(center: LngLat, radiusMeters: number): void;
}

export function CarMap({
  ref,
  initialCenter,
  cars,
  zones,
  selectedCarId,
  showUserLocation,
  onSelectCar,
  onRegionChange,
}: CarMapProps) {
  const scheme = useColorScheme() === 'dark' ? 'dark' : 'light';
  const colors = Colors[scheme];
  const camera = useRef<CameraRef>(null);

  useImperativeHandle(ref, () => ({
    flyTo: (center, zoom = 14) => camera.current?.flyTo({ center, zoom, duration: 800 }),
  }));

  const zoneShapes = useMemo<GeoJSON.FeatureCollection>(
    () => ({
      type: 'FeatureCollection',
      features: zones.map((zone) => ({
        type: 'Feature',
        id: zone.id,
        properties: { type: zone.type, name: zone.name },
        geometry: { type: 'Polygon', coordinates: [zone.outline] },
      })),
    }),
    [zones],
  );

  const carPoints = useMemo<GeoJSON.FeatureCollection>(
    () => ({
      type: 'FeatureCollection',
      features: cars.map((car) => ({
        type: 'Feature',
        id: car.id,
        properties: {
          id: car.id,
          carClass: car.class,
          label: `${car.energyLevel}%`,
          selected: car.id === selectedCarId,
        },
        geometry: { type: 'Point', coordinates: [car.longitude, car.latitude] },
      })),
    }),
    [cars, selectedCarId],
  );

  return (
    <Map
      style={StyleSheet.absoluteFill}
      mapStyle={MAP_STYLES[scheme]}
      logo={false}
      compass={false}
      attribution
      attributionPosition={{ bottom: 8, left: 8 }}
      onPress={(event) => {
        // Taps on a car are handled (and stopped) by the cars source; this is a tap on empty map.
        if (!('features' in event.nativeEvent) || event.nativeEvent.features.length === 0) onSelectCar(null);
      }}
      onRegionDidChange={(event) => {
        const { center, bounds } = event.nativeEvent;
        const [west, south, east, north] = bounds;
        // Half the diagonal covers the whole screen from its centre.
        onRegionChange(center, distanceMeters([west, south], [east, north]) / 2);
      }}>
      <Camera ref={camera} initialViewState={{ center: initialCenter, zoom: 13 }} minZoom={9} />

      <GeoJSONSource id="zones" data={zoneShapes}>
        <Layer
          id="no-parking-fill"
          type="fill"
          filter={['==', ['get', 'type'], 'NoParking']}
          paint={{ 'fill-color': colors.danger, 'fill-opacity': 0.18 }}
        />
        <Layer
          id="no-parking-line"
          type="line"
          filter={['==', ['get', 'type'], 'NoParking']}
          paint={{ 'line-color': colors.danger, 'line-width': 1.5 }}
        />
        <Layer
          id="operating-line"
          type="line"
          filter={['==', ['get', 'type'], 'Operating']}
          paint={{ 'line-color': colors.tint, 'line-width': 2.5, 'line-dasharray': [2, 1.5] }}
        />
      </GeoJSONSource>

      <GeoJSONSource
        id="cars"
        data={carPoints}
        hitbox={{ top: 12, right: 12, bottom: 12, left: 12 }}
        onPress={(event) => {
          event.stopPropagation();
          const id = event.nativeEvent.features[0]?.properties?.id;
          if (typeof id === 'string') onSelectCar(id);
        }}>
        <Layer
          id="car-halo"
          type="circle"
          filter={['==', ['get', 'selected'], true]}
          paint={{ 'circle-radius': 26, 'circle-color': colors.tint, 'circle-opacity': 0.25 }}
        />
        <Layer
          id="car-dot"
          type="circle"
          paint={{
            'circle-radius': ['case', ['==', ['get', 'selected'], true], 18, 15],
            'circle-color': [
              'match',
              ['get', 'carClass'],
              'Electric', CLASS_COLORS.Electric,
              'Comfort', CLASS_COLORS.Comfort,
              CLASS_COLORS.Economy,
            ],
            'circle-stroke-color': '#ffffff',
            'circle-stroke-width': 2,
          }}
        />
        <Layer
          id="car-label"
          type="symbol"
          layout={{
            'text-field': ['get', 'label'],
            'text-font': ['Noto Sans Regular'],
            'text-size': 10,
            'text-allow-overlap': true,
            'text-ignore-placement': true,
          }}
          paint={{ 'text-color': '#ffffff' }}
        />
      </GeoJSONSource>

      {showUserLocation && <UserLocation accuracy />}
    </Map>
  );
}

export const CLASS_COLORS = {
  Economy: '#208AEF',
  Comfort: '#6E56CF',
  Electric: '#1E8E3E',
} as const;
