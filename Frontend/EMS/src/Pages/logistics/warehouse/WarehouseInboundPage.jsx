import React, { useCallback, useEffect, useMemo, useState } from "react";
import {
  FaBoxes,
  FaChevronDown,
  FaChevronRight,
  FaClipboardList,
  FaExclamationTriangle,
  FaLayerGroup,
  FaPlus,
  FaRedo,
  FaWarehouse,
} from "react-icons/fa";
import {
  AppShell,
  EmptyState,
  ErrorBoundary,
  FormDrawer,
  Heatmap,
  KpiCard,
  LogisticsModuleHeader,
  ProgressBar,
  StatusPill,
  StepFlow,
  Toast,
  logisticsToast,
} from "../../../Logistics/components/shared";
import { getLogisticsErrorMessage } from "../../../Logistics/services/logisticsHttp";
import useLogisticsPermissions from "../../../Logistics/hooks/useLogisticsPermissions";
import warehouseService, {
  resolveCapacityTone,
} from "../../../services/logistics/warehouseService";

/**
 * Warehouse Management · Step 1 (/logistics/warehouse/inbound, Module #1009).
 * PHASE 1: Page shell, StepFlow, KPI row, expandable Zone > Rack > Bin tree, and Zone Heatmap.
 */
function WarehouseInboundView() {
  const perms = useLogisticsPermissions(1009, "Warehouse Management");

  const [warehouses, setWarehouses] = useState([]);
  const [selectedWarehouseId, setSelectedWarehouseId] = useState("");
  const [zones, setZones] = useState([]);
  const [isMockData, setIsMockData] = useState(false);

  const [loadingWarehouses, setLoadingWarehouses] = useState(true);
  const [loadingStructure, setLoadingStructure] = useState(true);
  const [loadError, setLoadError] = useState("");

  // Tree expansion & selection state
  const [selectedZoneId, setSelectedZoneId] = useState(null);
  const [expandedZones, setExpandedZones] = useState({});
  const [expandedRacks, setExpandedRacks] = useState({});

  // Add Zone dialog state (gated by perms.canAdd)
  const [addZoneOpen, setAddZoneOpen] = useState(false);
  const [zoneForm, setZoneForm] = useState({
    code: "",
    name: "",
    temperatureMode: "Ambient",
    initialFillPercent: "25",
  });
  const [savingZone, setSavingZone] = useState(false);

  const loadStructure = useCallback(async (whId) => {
    if (!whId) {
      setZones([]);
      setLoadingStructure(false);
      return;
    }
    setLoadingStructure(true);
    try {
      const structRes = await warehouseService.getStructure(whId);
      const nextZones = Array.isArray(structRes?.zones) ? structRes.zones : [];
      setZones(nextZones);
      setIsMockData((prev) => prev || Boolean(structRes?.isMockData));

      if (nextZones[0]) {
        setSelectedZoneId(nextZones[0].id);
        setExpandedZones({ [nextZones[0].id]: true });
        if (nextZones[0].racks?.[0]) {
          setExpandedRacks({ [nextZones[0].racks[0].id]: true });
        }
      } else {
        setSelectedZoneId(null);
        setExpandedZones({});
        setExpandedRacks({});
      }
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Failed to load warehouse structure.");
      setLoadError(msg);
      logisticsToast.error(msg);
    } finally {
      setLoadingStructure(false);
    }
  }, []);

  const loadInitial = useCallback(async () => {
    setLoadingWarehouses(true);
    setLoadError("");
    try {
      const whRes = await warehouseService.getWarehouses();
      const whList = Array.isArray(whRes?.warehouses) ? whRes.warehouses : [];
      setWarehouses(whList);
      setIsMockData(Boolean(whRes?.isMockData));

      if (whList[0]?.id) {
        setSelectedWarehouseId(whList[0].id);
        await loadStructure(whList[0].id);
      } else {
        setSelectedWarehouseId("");
        setZones([]);
        setLoadingStructure(false);
      }
    } catch (err) {
      const msg = getLogisticsErrorMessage(err, "Failed to load warehouses.");
      setLoadError(msg);
      logisticsToast.error(msg);
      setLoadingStructure(false);
    } finally {
      setLoadingWarehouses(false);
    }
  }, [loadStructure]);

  useEffect(() => {
    loadInitial();
  }, [loadInitial]);

  const selectedWarehouse = useMemo(
    () => warehouses.find((w) => w.id === selectedWarehouseId) || warehouses[0] || null,
    [selectedWarehouseId, warehouses]
  );

  const kpis = useMemo(() => {
    const pendingGrn = warehouses.reduce((s, w) => s + Number(w.pendingGrnCount || 0), 0);
    const putawayTasks = warehouses.reduce((s, w) => s + Number(w.putawayTaskCount || 0), 0);
    const capacityUsed =
      zones.length > 0
        ? Math.round(zones.reduce((s, z) => s + Number(z.fillPercent || 0), 0) / zones.length)
        : Number(selectedWarehouse?.capacityPercent || 0);
    return {
      warehousesCount: warehouses.length,
      pendingGrn,
      putawayTasks,
      capacityUsed,
    };
  }, [selectedWarehouse?.capacityPercent, warehouses, zones]);

  const heatmapCells = useMemo(
    () =>
      zones.map((z) => {
        const racksCount = (z.racks || []).length;
        const binsCount = (z.racks || []).reduce((sum, r) => sum + (r.bins || []).length, 0);
        return {
          id: z.id,
          label: `${z.code} · ${z.name}`,
          percent: z.fillPercent,
          tone: resolveCapacityTone(z.fillPercent),
          sublabel: `${racksCount} rack(s) · ${binsCount} bin(s)`,
          meta: z.temperatureMode,
        };
      }),
    [zones]
  );

  const handleWarehouseChange = async (nextId) => {
    setSelectedWarehouseId(nextId);
    await loadStructure(nextId);
  };

  const handleSelectZoneFromHeatmap = (cell) => {
    const targetZone = zones.find((z) => z.id === cell.id);
    setSelectedZoneId(cell.id);
    setExpandedZones((prev) => ({ ...prev, [cell.id]: true }));
    if (targetZone?.racks?.[0]) {
      setExpandedRacks((prev) => ({ ...prev, [targetZone.racks[0].id]: true }));
    }
  };

  const toggleZone = (zoneId) => {
    setSelectedZoneId(zoneId);
    setExpandedZones((prev) => ({ ...prev, [zoneId]: !prev[zoneId] }));
  };

  const toggleRack = (rackId) => {
    setExpandedRacks((prev) => ({ ...prev, [rackId]: !prev[rackId] }));
  };

  const handleAddZone = async (e) => {
    e.preventDefault();
    if (!selectedWarehouseId || !zoneForm.name.trim()) {
      logisticsToast.error("Zone name is required.");
      return;
    }
    setSavingZone(true);
    try {
      const res = await warehouseService.addZone(selectedWarehouseId, zoneForm);
      logisticsToast.success(`Zone ${res?.zone?.code || zoneForm.code} added.`);
      setAddZoneOpen(false);
      setZoneForm({ code: "", name: "", temperatureMode: "Ambient", initialFillPercent: "25" });
      await loadStructure(selectedWarehouseId);
    } catch (err) {
      logisticsToast.error(getLogisticsErrorMessage(err, "Failed to add zone."));
    } finally {
      setSavingZone(false);
    }
  };

  const loading = loadingWarehouses || loadingStructure;

  return (
    <AppShell>
      <LogisticsModuleHeader
        showHeader={false}
        moduleId={1009}
        moduleName="Warehouse Management"
        defaultCategory="Warehouse & Inventory"
        description="Manage Zone/Rack/Bin warehouse structure, capacity heatmap, GRN, and putaway operations."
        icon={FaWarehouse}
        banner={
          isMockData ? (
            <Toast
              variant="accent"
              title="Warehouse Mock Service Active"
              message="Using local Zone/Rack/Bin seed structure (/api/logistics/warehouses/* fallback)."
            />
          ) : null
        }
      />

      <StepFlow flowId="warehouse" currentStepKey="inbound" />

      {loadError && warehouses.length === 0 ? (
        <section className="log-card log-empty" role="alert">
          <div className="log-empty-icon" aria-hidden="true">
            <FaExclamationTriangle />
          </div>
          <h2 className="log-empty-title">Unable to load Warehouse data</h2>
          <p className="log-empty-msg">{loadError}</p>
          <button type="button" className="log-btn log-btn-primary" onClick={loadInitial}>
            <FaRedo /> Retry
          </button>
        </section>
      ) : (
        <>
          <div className="log-kpi-grid" aria-label="Warehouse summary KPIs">
            <KpiCard
              label="Warehouses"
              value={kpis.warehousesCount}
              hint="Active storage hubs"
              icon={FaWarehouse}
              tone="accent"
              loading={loading}
            />
            <KpiCard
              label="Pending GRN"
              value={kpis.pendingGrn}
              hint="Inbound receipts awaiting verification"
              icon={FaClipboardList}
              tone={kpis.pendingGrn > 0 ? "warn" : "ok"}
              loading={loading}
            />
            <KpiCard
              label="Putaway tasks"
              value={kpis.putawayTasks}
              hint="Staged pallets queued for binning"
              icon={FaBoxes}
              tone="accent"
              loading={loading}
            />
            <KpiCard
              label="Capacity used"
              value={`${kpis.capacityUsed}%`}
              hint={selectedWarehouse ? selectedWarehouse.name : "Active hub occupancy"}
              icon={FaLayerGroup}
              tone={resolveCapacityTone(kpis.capacityUsed)}
              loading={loading}
            />
          </div>

          <div className="log-wh-two-col">
            {/* Left Card: Warehouse Select + Add Zone + Zone > Rack > Bin Expandable Tree */}
            <section className="log-card" aria-label="Warehouse storage hierarchy">
              <div className="log-card-header">
                <div>
                  <h2 className="log-card-title">Structure: Zone &gt; Rack &gt; Bin</h2>
                  <p className="log-card-subtitle">
                    Expand zones to inspect racks and bin occupancy percentages
                  </p>
                </div>

                {perms.canAdd && (
                  <button
                    type="button"
                    className="log-btn log-btn-primary log-btn-sm"
                    disabled={!selectedWarehouseId}
                    onClick={() => setAddZoneOpen(true)}
                  >
                    <FaPlus aria-hidden="true" /> Add zone
                  </button>
                )}
              </div>

              <div style={{ marginBottom: "14px" }}>
                <label className="log-field">
                  <span className="log-field-label">Select Warehouse</span>
                  <select
                    className="log-select"
                    value={selectedWarehouseId}
                    disabled={loadingWarehouses || warehouses.length === 0}
                    onChange={(e) => handleWarehouseChange(e.target.value)}
                  >
                    {warehouses.map((wh) => (
                      <option key={wh.id} value={wh.id}>
                        {wh.code} — {wh.name} ({wh.city})
                      </option>
                    ))}
                  </select>
                </label>
              </div>

              {loading ? (
                <div style={{ display: "flex", flexDirection: "column", gap: "10px" }}>
                  {[1, 2, 3].map((k) => (
                    <div key={k} className="log-skeleton" style={{ height: "62px", width: "100%" }} />
                  ))}
                </div>
              ) : zones.length === 0 ? (
                <EmptyState
                  variant="compact"
                  icon={FaWarehouse}
                  title="No zones configured"
                  message="Add a storage zone to build racks and bins for this warehouse."
                  actionLabel={perms.canAdd ? "Add zone" : "Reload"}
                  onAction={() => (perms.canAdd ? setAddZoneOpen(true) : loadInitial())}
                />
              ) : (
                <div className="log-wh-tree" aria-label="Warehouse Zone Rack Bin hierarchy">
                  {zones.map((zone) => {
                    const isZoneOpen = Boolean(expandedZones[zone.id]);
                    const isSelected = selectedZoneId === zone.id;
                    const zoneTone = resolveCapacityTone(zone.fillPercent);

                    return (
                      <section
                        key={zone.id}
                        aria-label={`${zone.code} ${zone.name}`}
                        className={`log-wh-zone-card ${isSelected ? "is-selected" : ""}`.trim()}
                      >
                        <button
                          type="button"
                          className="log-wh-tree-btn"
                          aria-expanded={isZoneOpen}
                          onClick={() => toggleZone(zone.id)}
                        >
                          <div style={{ display: "flex", alignItems: "center", gap: "8px", minWidth: 0 }}>
                            {isZoneOpen ? (
                              <FaChevronDown aria-hidden="true" />
                            ) : (
                              <FaChevronRight aria-hidden="true" />
                            )}
                            <div>
                              <strong style={{ fontSize: "13px" }}>
                                {zone.code} · {zone.name}
                              </strong>
                              <div className="log-muted" style={{ fontSize: "11.5px" }}>
                                {(zone.racks || []).length} rack(s) · {zone.temperatureMode}
                              </div>
                            </div>
                          </div>

                          <StatusPill
                            status={zoneTone === "bad" ? "CRITICAL" : zoneTone === "warn" ? "WARNING" : "ACTIVE"}
                            tone={zoneTone}
                            label={`${zone.fillPercent}%`}
                            size="sm"
                            dot={false}
                          />
                        </button>

                        <ProgressBar
                          value={zone.fillPercent}
                          max={100}
                          tone={zoneTone}
                          label=""
                        />

                        {isZoneOpen && (
                          <div className="log-wh-rack-list">
                            {(zone.racks || []).map((rack) => {
                              const isRackOpen = Boolean(expandedRacks[rack.id]);
                              return (
                                <div key={rack.id} className="log-wh-rack-box">
                                  <button
                                    type="button"
                                    className="log-wh-tree-btn"
                                    aria-expanded={isRackOpen}
                                    onClick={() => toggleRack(rack.id)}
                                  >
                                    <span style={{ display: "flex", alignItems: "center", gap: "6px", fontSize: "12.5px", fontWeight: 600 }}>
                                      {isRackOpen ? (
                                        <FaChevronDown aria-hidden="true" />
                                      ) : (
                                        <FaChevronRight aria-hidden="true" />
                                      )}
                                      {rack.code} · {rack.name}
                                    </span>
                                    <span className="log-muted" style={{ fontSize: "11.5px" }}>
                                      {(rack.bins || []).length} bin(s)
                                    </span>
                                  </button>

                                  {isRackOpen && (
                                    <div className="log-wh-bin-list">
                                      {(rack.bins || []).map((bin) => {
                                        const binTone = resolveCapacityTone(bin.fillPercent);
                                        return (
                                          <div key={bin.id} className="log-wh-bin-row">
                                            <div>
                                              <strong>{bin.code}</strong>
                                              <div className="log-muted" style={{ fontSize: "11px" }}>
                                                {bin.skuHint}
                                              </div>
                                            </div>
                                            <StatusPill
                                              status={binTone === "bad" ? "CRITICAL" : binTone === "warn" ? "WARNING" : "ACTIVE"}
                                              tone={binTone}
                                              label={`${bin.fillPercent}% full`}
                                              size="sm"
                                              dot={false}
                                            />
                                          </div>
                                        );
                                      })}
                                    </div>
                                  )}
                                </div>
                              );
                            })}
                          </div>
                        )}
                      </section>
                    );
                  })}
                </div>
              )}
            </section>

            {/* Right Card: Zone Capacity Heatmap */}
            <section className="log-card" aria-label="Zone capacity heatmap">
              <div className="log-card-header">
                <div>
                  <h2 className="log-card-title">Capacity Heatmap</h2>
                  <p className="log-card-subtitle">
                    Click any zone tile to focus and expand it in the structure tree
                  </p>
                </div>
                <div style={{ display: "flex", gap: "6px", flexWrap: "wrap" }}>
                  <StatusPill status="ACTIVE" tone="accent" label="≤70%" size="sm" dot={false} />
                  <StatusPill status="WARNING" tone="warn" label=">70%" size="sm" dot={false} />
                  <StatusPill status="CRITICAL" tone="bad" label=">90%" size="sm" dot={false} />
                </div>
              </div>

              {loading ? (
                <div className="log-heatmap-grid">
                  {[1, 2, 3, 4].map((k) => (
                    <div key={k} className="log-skeleton" style={{ height: "86px", width: "100%" }} />
                  ))}
                </div>
              ) : (
                <Heatmap
                  ariaLabel="Zone capacity utilization tiles"
                  cells={heatmapCells}
                  selectedId={selectedZoneId}
                  onSelectCell={handleSelectZoneFromHeatmap}
                  emptyMessage="No zones available in the selected warehouse."
                />
              )}
            </section>
          </div>
        </>
      )}

      {/* Add Zone Drawer */}
      <FormDrawer
        open={addZoneOpen}
        size="sm"
        busy={savingZone}
        title="Add Storage Zone"
        subtitle={selectedWarehouse ? `Target hub: ${selectedWarehouse.name}` : ""}
        onClose={() => setAddZoneOpen(false)}
        footer={
          <>
            <button type="button" className="log-btn" onClick={() => setAddZoneOpen(false)}>
              Cancel
            </button>
            <button type="submit" form="add-wh-zone-form" className="log-btn log-btn-primary" disabled={savingZone}>
              {savingZone ? "Adding..." : "Save Zone"}
            </button>
          </>
        }
      >
        <form id="add-wh-zone-form" onSubmit={handleAddZone} style={{ display: "flex", flexDirection: "column", gap: "12px" }}>
          <label className="log-field">
            <span className="log-field-label">Zone Code</span>
            <input
              className="log-input"
              required
              placeholder="e.g. Z-E"
              value={zoneForm.code}
              onChange={(e) => setZoneForm((p) => ({ ...p, code: e.target.value }))}
            />
          </label>
          <label className="log-field">
            <span className="log-field-label">Zone Name</span>
            <input
              className="log-input"
              required
              placeholder="e.g. Bulk Pallet Overflow"
              value={zoneForm.name}
              onChange={(e) => setZoneForm((p) => ({ ...p, name: e.target.value }))}
            />
          </label>
          <div className="log-grid-2">
            <label className="log-field">
              <span className="log-field-label">Environment</span>
              <select
                className="log-select"
                value={zoneForm.temperatureMode}
                onChange={(e) => setZoneForm((p) => ({ ...p, temperatureMode: e.target.value }))}
              >
                <option value="Ambient">Ambient</option>
                <option value="Chilled 2–8°C">Chilled 2–8°C</option>
                <option value="Frozen -20°C">Frozen -20°C</option>
                <option value="Ventilated">Ventilated</option>
              </select>
            </label>
            <label className="log-field">
              <span className="log-field-label">Initial Usage (%)</span>
              <input
                type="number"
                min="0"
                max="100"
                className="log-input"
                value={zoneForm.initialFillPercent}
                onChange={(e) => setZoneForm((p) => ({ ...p, initialFillPercent: e.target.value }))}
              />
            </label>
          </div>
        </form>
      </FormDrawer>
    </AppShell>
  );
}

function WarehouseInboundPage() {
  return (
    <ErrorBoundary moduleName="Warehouse Management">
      <WarehouseInboundView />
    </ErrorBoundary>
  );
}

export default WarehouseInboundPage;
