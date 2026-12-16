import React, { useEffect, useRef, useState } from "react";
import L from "leaflet";
import "leaflet/dist/leaflet.css";
import { FaCompressArrowsAlt, FaSearchMinus, FaSearchPlus } from "react-icons/fa";

const DEFAULT_CENTER = [20.5937, 75.5];
const DEFAULT_ZOOM = 5;

function readCssToken(el, tokenName, fallback) {
  if (!el || typeof window === "undefined") return fallback;
  const val = window.getComputedStyle(el).getPropertyValue(tokenName).trim();
  return val || fallback;
}

function escapeHtml(value) {
  return String(value ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

/**
 * Cluster markers on viewport pixel distance when zoomed out and fleet count > 6.
 * Always keeps selected marker unclustered so its focus ring remains visible.
 */
function buildDisplayNodes(map, markers, selectedMarkerId, currentZoom) {
  const valid = markers.filter(
    (m) => Number.isFinite(Number(m.lat)) && Number.isFinite(Number(m.lng))
  );
  if (!map || valid.length <= 6 || currentZoom >= 10) {
    return valid.map((marker) => ({ type: "single", marker }));
  }

  const thresholdPx = 42;
  const buckets = [];
  const selected = valid.find((m) => String(m.id) === String(selectedMarkerId)) || null;
  const clusterable = selected
    ? valid.filter((m) => String(m.id) !== String(selected.id))
    : valid;

  clusterable.forEach((m) => {
    const pt = map.latLngToLayerPoint([Number(m.lat), Number(m.lng)]);
    const match = buckets.find((b) => pt.distanceTo(b.anchorPoint) < thresholdPx);
    if (match) {
      match.items.push(m);
    } else {
      buckets.push({ anchorPoint: pt, items: [m] });
    }
  });

  const nodes = buckets.map((b) => {
    if (b.items.length === 1) {
      return { type: "single", marker: b.items[0] };
    }
    const lat = b.items.reduce((sum, i) => sum + Number(i.lat), 0) / b.items.length;
    const lng = b.items.reduce((sum, i) => sum + Number(i.lng), 0) / b.items.length;
    return {
      type: "cluster",
      lat,
      lng,
      items: b.items,
      hasStale: b.items.some((i) => i.tone === "bad"),
    };
  });

  if (selected) {
    nodes.push({ type: "single", marker: selected });
  }
  return nodes;
}

/**
 * Interactive Leaflet + OpenStreetMap corridor map panel supporting:
 * - Green (live) & red (stale) vehicle markers with ring around selected marker
 * - Dashed geofence circles with tooltips/labels
 * - Route & replay trail polylines + active replay pin
 * - Automatic bounds fit after filtering and spatial marker clustering
 */
function MapPanel({
  title = "Live Corridor Map",
  subtitle = "",
  toolbar = null,
  routes = [],
  geofences = [],
  markers = [],
  trailPoints = [],
  activeReplayPoint = null,
  selectedMarkerId = null,
  onSelectMarker,
  fitKey = "",
  height = 420,
}) {
  const hostRef = useRef(null);
  const mapRef = useRef(null);
  const layersRef = useRef(null);
  const onSelectRef = useRef(onSelectMarker);
  const lastFitKeyRef = useRef(null);
  const [zoomLevel, setZoomLevel] = useState(DEFAULT_ZOOM);

  useEffect(() => {
    onSelectRef.current = onSelectMarker;
  }, [onSelectMarker]);

  useEffect(() => {
    const container = hostRef.current;
    if (!container || mapRef.current) return undefined;

    const map = L.map(container, {
      center: DEFAULT_CENTER,
      zoom: DEFAULT_ZOOM,
      zoomControl: false,
      attributionControl: true,
    });

    L.tileLayer("https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png", {
      maxZoom: 18,
      attribution: "&copy; OpenStreetMap contributors",
    }).addTo(map);

    const group = L.layerGroup().addTo(map);
    const handleZoom = () => setZoomLevel(map.getZoom());
    map.on("zoomend", handleZoom);

    mapRef.current = map;
    layersRef.current = group;

    const rafId = window.requestAnimationFrame(() => {
      map.invalidateSize();
    });

    return () => {
      window.cancelAnimationFrame(rafId);
      map.off("zoomend", handleZoom);
      map.remove();
      mapRef.current = null;
      layersRef.current = null;
    };
  }, []);

  useEffect(() => {
    const map = mapRef.current;
    const layerGroup = layersRef.current;
    const host = hostRef.current;
    if (!map || !layerGroup) return;

    layerGroup.clearLayers();
    const accentColor = readCssToken(host, "--log-accent", "currentColor");

    // 1. Background corridor polylines
    routes.forEach((rt) => {
      const pts = (rt.points || [])
        .filter((p) => Number.isFinite(Number(p.lat)) && Number.isFinite(Number(p.lng)))
        .map((p) => [Number(p.lat), Number(p.lng)]);
      if (pts.length >= 2) {
        L.polyline(pts, {
          color: accentColor,
          weight: 2.5,
          opacity: 0.45,
          dashArray: "6 5",
        }).addTo(layerGroup);
      }
    });

    // 2. Dashed geofence circles with labels
    geofences.forEach((gf) => {
      if (!Number.isFinite(Number(gf.lat)) || !Number.isFinite(Number(gf.lng))) return;
      const circle = L.circle([Number(gf.lat), Number(gf.lng)], {
        radius: Number(gf.radiusMeters || 4000),
        color: accentColor,
        weight: 1.8,
        dashArray: "5 5",
        fillColor: accentColor,
        fillOpacity: 0.1,
      }).addTo(layerGroup);

      if (gf.label) {
        circle.bindTooltip(escapeHtml(gf.label), {
          permanent: true,
          direction: "top",
          className: "log-leaflet-tooltip",
        });
      }
    });

    // 3. Selected vehicle trail replay polyline + scrubber pin
    const trailCoords = (trailPoints || [])
      .filter((p) => Number.isFinite(Number(p.lat)) && Number.isFinite(Number(p.lng)))
      .map((p) => [Number(p.lat), Number(p.lng)]);
    if (trailCoords.length >= 2) {
      L.polyline(trailCoords, {
        color: accentColor,
        weight: 3.5,
        opacity: 0.9,
      }).addTo(layerGroup);
    }
    if (
      activeReplayPoint &&
      Number.isFinite(Number(activeReplayPoint.lat)) &&
      Number.isFinite(Number(activeReplayPoint.lng))
    ) {
      const replayIcon = L.divIcon({
        className: "log-leaflet-pin-wrap",
        html: `<div class="log-leaflet-replay-dot"></div>`,
        iconSize: [14, 14],
        iconAnchor: [7, 7],
      });
      L.marker([Number(activeReplayPoint.lat), Number(activeReplayPoint.lng)], {
        icon: replayIcon,
        zIndexOffset: 400,
      })
        .bindTooltip(
          escapeHtml(`${activeReplayPoint.locationLabel} (${activeReplayPoint.speedKmh} km/h)`),
          { className: "log-leaflet-tooltip" }
        )
        .addTo(layerGroup);
    }

    // 4. Clustered or single vehicle markers
    const nodes = buildDisplayNodes(map, markers, selectedMarkerId, zoomLevel);
    nodes.forEach((node) => {
      if (node.type === "cluster") {
        const clusterIcon = L.divIcon({
          className: "log-leaflet-pin-wrap",
          html: `<div class="log-leaflet-cluster ${node.hasStale ? "has-stale" : ""}">${node.items.length}</div>`,
          iconSize: [34, 34],
          iconAnchor: [17, 17],
        });
        const clusterMarker = L.marker([node.lat, node.lng], {
          icon: clusterIcon,
        }).addTo(layerGroup);
        clusterMarker.bindTooltip(
          escapeHtml(`${node.items.length} vehicles nearby — click to zoom`),
          { className: "log-leaflet-tooltip" }
        );
        clusterMarker.on("click", () => {
          const clusterBounds = L.latLngBounds(
            node.items.map((i) => [Number(i.lat), Number(i.lng)])
          );
          map.fitBounds(clusterBounds, { padding: [48, 48], maxZoom: 12 });
        });
        return;
      }

      const { marker } = node;
      const isSelected = String(marker.id) === String(selectedMarkerId);
      const toneClass = marker.tone === "bad" ? "tone-bad" : marker.tone === "accent" ? "tone-accent" : "";
      const pinIcon = L.divIcon({
        className: "log-leaflet-pin-wrap",
        html: `<div class="log-leaflet-pin ${toneClass} ${isSelected ? "is-selected" : ""}">${escapeHtml(marker.shortCode || "T")}</div>`,
        iconSize: [28, 28],
        iconAnchor: [14, 14],
      });

      const leafMarker = L.marker([Number(marker.lat), Number(marker.lng)], {
        icon: pinIcon,
        zIndexOffset: isSelected ? 500 : 100,
      }).addTo(layerGroup);

      leafMarker.bindTooltip(escapeHtml(marker.tooltip || marker.label), {
        className: "log-leaflet-tooltip",
      });
      leafMarker.on("click", () => onSelectRef.current?.(marker));
    });
  }, [activeReplayPoint, geofences, markers, routes, selectedMarkerId, trailPoints, zoomLevel]);

  // Fit bounds when filter criteria (`fitKey`) changes or map first receives markers
  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;
    const valid = markers.filter(
      (m) => Number.isFinite(Number(m.lat)) && Number.isFinite(Number(m.lng))
    );
    if (valid.length === 0) return;

    if (lastFitKeyRef.current !== fitKey) {
      lastFitKeyRef.current = fitKey;
      const bounds = L.latLngBounds(valid.map((m) => [Number(m.lat), Number(m.lng)]));
      map.fitBounds(bounds, { padding: [40, 40], maxZoom: 11 });
    }
  }, [fitKey, markers]);

  const handleFitVisible = () => {
    const map = mapRef.current;
    if (!map) return;
    const valid = markers.filter(
      (m) => Number.isFinite(Number(m.lat)) && Number.isFinite(Number(m.lng))
    );
    if (valid.length === 0) {
      map.setView(DEFAULT_CENTER, DEFAULT_ZOOM);
      return;
    }
    const bounds = L.latLngBounds(valid.map((m) => [Number(m.lat), Number(m.lng)]));
    map.fitBounds(bounds, { padding: [40, 40], maxZoom: 11 });
  };

  return (
    <section className="log-map-panel" aria-label={title}>
      <div className="log-map-toolbar">
        <div>
          <strong style={{ fontSize: "13.5px" }}>{title}</strong>
          {subtitle && (
            <div className="log-muted" style={{ fontSize: "12px" }}>
              {subtitle}
            </div>
          )}
        </div>

        <div style={{ display: "flex", gap: "6px", alignItems: "center", flexWrap: "wrap" }}>
          <button
            type="button"
            className="log-btn log-btn-sm"
            aria-label="Zoom out map"
            onClick={() => mapRef.current?.zoomOut()}
          >
            <FaSearchMinus aria-hidden="true" />
          </button>
          <button
            type="button"
            className="log-btn log-btn-sm"
            aria-label="Fit map to visible vehicles"
            title="Fit map to visible vehicles"
            onClick={handleFitVisible}
          >
            <FaCompressArrowsAlt aria-hidden="true" /> Fit
          </button>
          <button
            type="button"
            className="log-btn log-btn-sm"
            aria-label="Zoom in map"
            onClick={() => mapRef.current?.zoomIn()}
          >
            <FaSearchPlus aria-hidden="true" />
          </button>
        </div>
      </div>

      {toolbar && (
        <div
          style={{
            padding: "10px 14px",
            borderBottom: "1px solid var(--log-border)",
            background: "var(--log-card)",
          }}
        >
          {toolbar}
        </div>
      )}

      <div className="log-leaflet-wrap" style={{ height: `${height}px` }}>
        <div ref={hostRef} className="log-leaflet-canvas" />
      </div>
    </section>
  );
}

export default MapPanel;
