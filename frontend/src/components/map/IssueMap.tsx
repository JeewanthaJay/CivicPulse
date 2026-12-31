import { useEffect, useMemo, useRef, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import L, { type LatLngTuple, type LeafletMouseEvent, type Marker as LeafletMarker } from 'leaflet';
import { MapContainer, Marker, Popup, TileLayer, useMap, useMapEvents } from 'react-leaflet';
import type { IssueMapPoint, IssuePriority } from '@/lib/types';
import { cn, formatDate, PRIORITY_META, STATUS_META } from '@/lib/utils';

/**
 * Default map view (Colombo city centre). Coordinates come from the browser's geolocation or a map click;
 * nothing is reverse-geocoded on the client.
 */
export const DEFAULT_MAP_CENTER: LatLngTuple = [6.9271, 79.8612];

const TILE_URL = 'https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png';
const TILE_ATTRIBUTION =
  '&copy; <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noreferrer">OpenStreetMap</a> contributors';

const PRIORITY_SIZE: Record<IssuePriority, number> = { Low: 18, Medium: 22, High: 26, Critical: 30 };

function pointIcon(point: IssueMapPoint, selected: boolean) {
  const size = selected ? Math.max(PRIORITY_SIZE[point.priority], 26) + 4 : PRIORITY_SIZE[point.priority];
  const color = STATUS_META[point.status].hex;
  return L.divIcon({
    className: 'civic-marker-wrapper',
    html: `<span class="civic-marker${selected ? ' civic-marker--selected' : ''}" style="width:${size}px;height:${size}px;background:${color}"></span>`,
    iconSize: [size, size],
    iconAnchor: [size / 2, size / 2],
    popupAnchor: [0, -size / 2],
  });
}

function pickerIcon() {
  return L.divIcon({
    className: 'civic-marker-wrapper',
    html: '<span class="civic-pin"></span>',
    iconSize: [30, 30],
    iconAnchor: [15, 15],
    popupAnchor: [0, -16],
  });
}

/** Keeps Leaflet's internal size in sync with the container and moves the view when `focus` changes. */
function MapController({ focus, invalidateOnMount = true }: { focus?: { latitude: number; longitude: number; zoom?: number } | null; invalidateOnMount?: boolean }) {
  const map = useMap();

  useEffect(() => {
    if (!invalidateOnMount) return;
    const timer = setTimeout(() => map.invalidateSize(), 60);
    return () => clearTimeout(timer);
  }, [map, invalidateOnMount]);

  const focusKey = focus ? `${focus.latitude},${focus.longitude},${focus.zoom ?? ''}` : '';
  useEffect(() => {
    if (!focus) return;
    // Only react to the coordinates/zoom themselves, not to a new object identity.
    map.flyTo([focus.latitude, focus.longitude], focus.zoom ?? Math.max(map.getZoom(), 15), { duration: 0.6 });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [focusKey, map]);

  return null;
}

/** Fits the map to the current result set whenever `fitKey` changes. */
function FitBoundsController({ fitKey, points }: { fitKey: string; points: IssueMapPoint[] }) {
  const map = useMap();
  const pointsRef = useRef(points);
  pointsRef.current = points;

  useEffect(() => {
    if (!fitKey) return;
    const current = pointsRef.current;
    if (current.length === 0) return;
    const bounds = L.latLngBounds(current.map((point) => [point.latitude, point.longitude] as LatLngTuple));
    map.fitBounds(bounds, { padding: [48, 48], maxZoom: 15, animate: false });
  }, [fitKey, map]);

  return null;
}

// ---------------------------------------------------------------------------
// Read-only community map with selectable issue markers
// ---------------------------------------------------------------------------

export interface PointsMapProps {
  points: IssueMapPoint[];
  selectedId?: string | null;
  onSelect?: (id: string) => void;
  /** When provided, the map flies to these coordinates whenever they change. */
  focus?: { latitude: number; longitude: number; zoom?: number } | null;
  /** When the value changes (and is non-empty), the view is fitted to all `points`. */
  fitKey?: string;
  center?: LatLngTuple;
  zoom?: number;
  className?: string;
  /** Rendered above the map (for example a legend). */
  children?: ReactNode;
}

export function PointsMap({ points, selectedId, onSelect, focus, fitKey = '', center = DEFAULT_MAP_CENTER, zoom = 12, className, children }: PointsMapProps) {
  const selected = useMemo(() => points.find((point) => point.id === selectedId) ?? null, [points, selectedId]);

  return (
    <div className={cn('relative overflow-hidden rounded-xl border bg-card shadow-card', className)}>
      <MapContainer center={center} zoom={zoom} scrollWheelZoom className="h-full w-full" attributionControl>
        <TileLayer url={TILE_URL} attribution={TILE_ATTRIBUTION} />
        <MapController focus={focus} />
        <FitBoundsController fitKey={fitKey} points={points} />
        {points.map((point) => {
          const isSelected = point.id === selectedId;
          return (
            <Marker
              key={point.id}
              position={[point.latitude, point.longitude]}
              icon={pointIcon(point, isSelected)}
              zIndexOffset={isSelected ? 1000 : 0}
              eventHandlers={{ click: () => onSelect?.(point.id) }}
            >
              <Popup>
                <div className="min-w-52 max-w-64">
                  <p className="font-mono text-[11px] font-semibold text-primary">{point.referenceNumber}</p>
                  <p className="mt-0.5 text-sm font-semibold leading-snug text-foreground">{point.title}</p>
                  <div className="mt-2 flex flex-wrap items-center gap-1.5">
                    <span
                      className="inline-flex items-center gap-1.5 rounded-full px-2 py-0.5 text-[11px] font-medium text-foreground"
                      style={{ backgroundColor: `${STATUS_META[point.status].hex}1f` }}
                    >
                      <span className="size-1.5 rounded-full" style={{ backgroundColor: STATUS_META[point.status].hex }} />
                      {STATUS_META[point.status].label}
                    </span>
                    <span className="text-[11px] font-medium" style={{ color: PRIORITY_META[point.priority].hex }}>
                      {point.priority} priority
                    </span>
                  </div>
                  <p className="mt-1.5 text-[11px] text-muted-foreground">
                    {point.categoryName} · {formatDate(point.createdAt)}
                  </p>
                  <Link
                    to={`/issues/${point.id}`}
                    className="mt-2.5 inline-flex items-center text-xs font-semibold text-primary hover:underline"
                  >
                    View issue details
                  </Link>
                </div>
              </Popup>
            </Marker>
          );
        })}
      </MapContainer>
      {children}
      {selected ? (
        <div className="pointer-events-none absolute top-3 left-3 z-[500] max-w-[70%] rounded-lg border bg-card/95 px-3 py-2 text-xs shadow-elevated backdrop-blur">
          <span className="font-mono font-semibold text-primary">{selected.referenceNumber}</span>{' '}
          <span className="font-medium text-foreground">{selected.title}</span>
        </div>
      ) : null}
    </div>
  );
}

// ---------------------------------------------------------------------------
// Interactive location picker (click or drag the pin)
// ---------------------------------------------------------------------------

export interface Coordinates {
  latitude: number;
  longitude: number;
}

function ClickToPick({ onPick }: { onPick: (coords: Coordinates) => void }) {
  useMapEvents({
    click(event: LeafletMouseEvent) {
      onPick({ latitude: event.latlng.lat, longitude: event.latlng.lng });
    },
  });
  return null;
}

export function LocationPicker({
  value,
  onChange,
  className,
  center = DEFAULT_MAP_CENTER,
  zoom = 12,
}: {
  value: Coordinates | null;
  onChange: (coords: Coordinates) => void;
  className?: string;
  center?: LatLngTuple;
  zoom?: number;
}) {
  const focus = useMemo(() => (value ? { latitude: value.latitude, longitude: value.longitude, zoom: 16 } : null), [value]);

  return (
    <div className={cn('relative h-72 overflow-hidden rounded-xl border bg-card md:h-80', className)}>
      <MapContainer center={value ? [value.latitude, value.longitude] : center} zoom={value ? 16 : zoom} scrollWheelZoom className="h-full w-full">
        <TileLayer url={TILE_URL} attribution={TILE_ATTRIBUTION} />
        <ClickToPick onPick={onChange} />
        <MapController focus={focus} invalidateOnMount={false} />
        {value ? (
          <Marker
            position={[value.latitude, value.longitude]}
            icon={pickerIcon()}
            draggable
            eventHandlers={{
              dragend: (event) => {
                const marker = event.target as LeafletMarker;
                const latLng = marker.getLatLng();
                onChange({ latitude: latLng.lat, longitude: latLng.lng });
              },
            }}
          />
        ) : null}
      </MapContainer>
      {!value ? (
        <div className="pointer-events-none absolute inset-x-0 bottom-6 z-[500] flex justify-center px-4">
          <p className="rounded-full border bg-card/95 px-4 py-1.5 text-xs font-medium text-foreground shadow-elevated backdrop-blur">
            Click on the map to mark the exact location
          </p>
        </div>
      ) : null}
    </div>
  );
}

// ---------------------------------------------------------------------------
// Small read-only map used on the issue detail page
// ---------------------------------------------------------------------------

export function SinglePointMap({ latitude, longitude, label, className }: { latitude: number; longitude: number; label?: string; className?: string }) {
  const position: LatLngTuple = [latitude, longitude];
  const icon = useMemo(
    () =>
      L.divIcon({
        className: 'civic-marker-wrapper',
        html: '<span class="civic-pin"></span>',
        iconSize: [30, 30],
        iconAnchor: [15, 15],
      }),
    [],
  );

  return (
    <div className={cn('relative h-56 overflow-hidden rounded-xl border', className)}>
      <MapContainer center={position} zoom={16} scrollWheelZoom={false} dragging={false} doubleClickZoom={false} className="h-full w-full">
        <TileLayer url={TILE_URL} attribution={TILE_ATTRIBUTION} />
        <Marker position={position} icon={icon} interactive={false} />
      </MapContainer>
      {label ? (
        <div className="pointer-events-none absolute top-2 left-2 z-[500] max-w-[80%] rounded-lg border bg-card/95 px-2.5 py-1 text-xs font-medium text-foreground shadow-card backdrop-blur">
          {label}
        </div>
      ) : null}
    </div>
  );
}
