import { useEffect, useRef } from 'react'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import './AisMap.css'
import type { AisPosition, AisStatus } from './ais-api'

// NP-15: the map of AIS observations, loaded as its own chunk (React.lazy) so Leaflet is not part of the start bundle. Leaflet 1.9.4 (BSD-2-Clause).
// No default marker image (it would be fetched): every observation is a circle marker. Without operator tiles (the default) no request leaves for a tile
// server: the map shows a latitude/longitude grid and the markers only.
export type AisMapProps = {
  items: readonly AisPosition[]; map: AisStatus['map']; label: string
  /** Text of the tooltip of one observation ("AIS gözlemi · …"). */
  describe: (item: AisPosition) => string
}
const graticule = (step: number) => {
  const lines: L.LatLngExpression[][] = []
  for (let lat = -90 + step; lat < 90; lat += step) lines.push([[lat, -180], [lat, 180]])
  for (let lon = -180; lon <= 180; lon += step) lines.push([[-85, lon], [85, lon]])
  return lines
}

export function escapeHtml(text: string): string {
  return text.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!)
}

function textElement(text: string): HTMLElement {
  const span = document.createElement('span')
  span.textContent = text
  return span
}

export default function AisMap({ items, map: settings, label, describe }: AisMapProps) {
  const host = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!host.current) return
    const tiles = settings.tilesEnabled && settings.tileUrlTemplate !== null
    const map = L.map(host.current, { attributionControl: tiles, maxZoom: settings.maxZoom, minZoom: 1, worldCopyJump: true, maxBounds: [[-90, -540], [90, 540]] })
    // Leaflet writes attribution and tooltip strings as HTML; operator and vessel text goes in as text only.
    if (tiles) {
      map.attributionControl.setPrefix(false)
      L.tileLayer(settings.tileUrlTemplate!, { attribution: escapeHtml(settings.attribution ?? ''), maxZoom: settings.maxZoom }).addTo(map)
    }
    else for (const line of graticule(15)) L.polyline(line, { className: 'ais-map__graticule', weight: 1, opacity: 0.6, interactive: false }).addTo(map)
    const points: L.LatLngTuple[] = []
    for (const item of items) {
      if (item.latitude === null || item.longitude === null) continue
      const at: L.LatLngTuple = [item.latitude, item.longitude]
      points.push(at)
      L.circleMarker(at, { radius: 7, className: 'ais-map__marker', weight: 2, fillOpacity: 0.85 }).bindTooltip(textElement(describe(item))).addTo(map)
    }
    if (points.length === 1) map.setView(points[0], Math.min(8, settings.maxZoom))
    else if (points.length > 1) map.fitBounds(L.latLngBounds(points), { padding: [24, 24], maxZoom: Math.min(8, settings.maxZoom) })
    else map.setView([20, 0], 2)
    return () => { map.remove() }
  }, [items, settings, describe])
  return <div ref={host} role="region" aria-label={label} data-testid="ais-map-canvas" className="ais-map__canvas" style={{ height: '28rem', width: '100%' }}/>
}
