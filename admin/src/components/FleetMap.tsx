import type { FeatureCollection } from 'geojson'
import {
  Map as MapLibreMap,
  NavigationControl,
  setWorkerUrl,
  type GeoJSONSource,
  type MapMouseEvent,
} from 'maplibre-gl'
import workerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?url'
import 'maplibre-gl/dist/maplibre-gl.css'
import { useEffect, useRef, useState } from 'react'

import type { AdminCar, Zone } from '../api/types'
import { STATUS_COLORS } from '../fleet'

/** Free OpenStreetMap vector tiles, no API key (https://openfreemap.org). */
const STYLE_URL = 'https://tiles.openfreemap.org/styles/positron'
const BISHKEK: [number, number] = [74.6037, 42.8765]

// maplibre-gl works out its worker's address at runtime, so bundlers don't ship the file by themselves.
// Importing it with ?url makes Vite copy it into the build and gives us its final URL.
setWorkerUrl(workerUrl)

interface Props {
  cars: AdminCar[]
  zones: Zone[]
  selectedId: string | null
  onSelect(id: string | null): void
}

export function FleetMap({ cars, zones, selectedId, onSelect }: Props) {
  const container = useRef<HTMLDivElement>(null)
  const mapRef = useRef<MapLibreMap | null>(null)
  const onSelectRef = useRef(onSelect)
  const [loaded, setLoaded] = useState(false)

  useEffect(() => {
    onSelectRef.current = onSelect
  }, [onSelect])

  // Create the map once; data is pushed into its sources by the effects below.
  useEffect(() => {
    if (!container.current) return
    const map = new MapLibreMap({ container: container.current, style: STYLE_URL, center: BISHKEK, zoom: 12 })
    map.addControl(new NavigationControl({ showCompass: false }), 'top-right')
    mapRef.current = map

    map.on('load', () => {
      map.addSource('zones', { type: 'geojson', data: emptyCollection() })
      map.addLayer({
        id: 'no-parking',
        type: 'fill',
        source: 'zones',
        filter: ['==', ['get', 'type'], 'NoParking'],
        paint: { 'fill-color': '#d93036', 'fill-opacity': 0.15, 'fill-outline-color': '#d93036' },
      })
      map.addLayer({
        id: 'operating',
        type: 'line',
        source: 'zones',
        filter: ['==', ['get', 'type'], 'Operating'],
        paint: { 'line-color': '#208aef', 'line-width': 2, 'line-dasharray': [2, 1.5] },
      })

      map.addSource('cars', { type: 'geojson', data: emptyCollection() })
      map.addLayer({
        id: 'car-selected',
        type: 'circle',
        source: 'cars',
        filter: ['==', ['get', 'selected'], true],
        paint: { 'circle-radius': 18, 'circle-color': '#208aef', 'circle-opacity': 0.25 },
      })
      map.addLayer({
        id: 'cars',
        type: 'circle',
        source: 'cars',
        paint: {
          'circle-radius': 9,
          'circle-color': ['get', 'color'],
          'circle-stroke-color': '#ffffff',
          'circle-stroke-width': 2,
        },
      })
      map.addLayer({
        id: 'car-labels',
        type: 'symbol',
        source: 'cars',
        minzoom: 13,
        layout: {
          'text-field': ['get', 'plate'],
          'text-font': ['Noto Sans Regular'],
          'text-size': 11,
          'text-offset': [0, 1.4],
          'text-anchor': 'top',
        },
        paint: { 'text-color': '#16181d', 'text-halo-color': '#ffffff', 'text-halo-width': 1.5 },
      })

      map.on('click', (event: MapMouseEvent) => {
        const [car] = map.queryRenderedFeatures(event.point, { layers: ['cars'] })
        onSelectRef.current(car ? String(car.properties.id) : null)
      })
      map.on('mouseenter', 'cars', () => (map.getCanvas().style.cursor = 'pointer'))
      map.on('mouseleave', 'cars', () => (map.getCanvas().style.cursor = ''))

      setLoaded(true)
    })

    return () => {
      map.remove()
      mapRef.current = null
    }
  }, [])

  useEffect(() => {
    if (!loaded) return
    mapRef.current?.getSource<GeoJSONSource>('zones')?.setData({
      type: 'FeatureCollection',
      features: zones.map((zone) => ({
        type: 'Feature',
        properties: { type: zone.type, name: zone.name },
        geometry: { type: 'Polygon', coordinates: [zone.outline] },
      })),
    })
  }, [loaded, zones])

  useEffect(() => {
    if (!loaded) return
    mapRef.current?.getSource<GeoJSONSource>('cars')?.setData({
      type: 'FeatureCollection',
      features: cars.map((car) => ({
        type: 'Feature',
        properties: {
          id: car.id,
          plate: car.plateNumber,
          color: STATUS_COLORS[car.status],
          selected: car.id === selectedId,
        },
        geometry: { type: 'Point', coordinates: [car.longitude, car.latitude] },
      })),
    })
  }, [loaded, cars, selectedId])

  // Bring the selected car into view (e.g. when it was picked from the list).
  const selected = cars.find((car) => car.id === selectedId)
  const selectedLng = selected?.longitude
  const selectedLat = selected?.latitude
  useEffect(() => {
    const map = mapRef.current
    if (!loaded || !map || selectedLng === undefined || selectedLat === undefined) return
    if (!map.getBounds().contains([selectedLng, selectedLat])) {
      map.easeTo({ center: [selectedLng, selectedLat], zoom: Math.max(map.getZoom(), 14) })
    }
  }, [loaded, selectedId, selectedLng, selectedLat])

  return <div ref={container} className="fleet-map" />
}

function emptyCollection(): FeatureCollection {
  return { type: 'FeatureCollection', features: [] }
}
