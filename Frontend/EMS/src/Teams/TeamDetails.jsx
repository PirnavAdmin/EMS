import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { FaArrowLeft } from "react-icons/fa";
import { addDays, addWeeks, format, startOfWeek } from "date-fns";
import { toastError, toastInfo, toastSuccess } from "@/components/common/Toast/toastService";
import { useLocation, useNavigate, useParams } from "react-router-dom";
import "./Teams.css";
import EmptyState from "../components/EmptyState";
import { CardSkeleton, TableSkeleton } from "../components/Skeletons";
import TeamMembersTable from "./TeamMembersTable";
import AddMembersModal from "./AddMembersModal";
import TeamRequestPanels from "./TeamRequestPanels";
import TeamChangeRequestPanel from "./TeamChangeRequestPanel";
import TeamReportingDays from "./TeamReportingDays";
import AssignTeamShiftModal from "./AssignTeamShiftModal";
import AssignWeekendsModal from "./AssignWeekendsModal";
import CreateShiftModal from "./CreateShiftModal";
import { ShiftChangeModal, ShiftSwapModal } from "./ShiftRequestModal";
import OverrideMemberModal from "./OverrideMemberModal";
import EditTeamModal from "./EditTeamModal";
import DeleteTeamModal from "./DeleteTeamModal";
import RemoveMemberModal from "./RemoveMemberModal";
import { notifyTeamDataChanged, subscribeToTeamDataChanges } from "./teamDataSync";
import { BASE_URL } from "../api/config";
import { API_ENDPOINTS } from "../api/endpoints";
import {
  addTeamMembers,
  deleteTeam,
  getMyTeam,
  getTeamById,
  getTeams,
  removeTeamMember,
  updateTeam,
  updateTeamMemberOverride,
  updateTeamReportingDays,
  updateTeamWeeklyOff
} from "../services/teamService";
import {
  createHrmsSettingsRecord,
  deleteHrmsSettingsRecord,
  listHrmsSettings
} from "../services/hrmsSettingsService";
import {
  createShiftChangeRequest
} from "../services/ShiftRequestService";
import { getApiErrorMessage } from "../services/superAdminService";
import { createSwap } from "../services/shiftSwapApi";
import { getMyEmployeeFullDetail } from "../services/employeeService";
import { shiftModulesConfig } from "../Pages/Settings/hrmsSettingsConfig";
import {
  hasDeletePermission,
  hasAddPermission,
  hasEditPermission,
  hasRole,
  isAdmin,
  hasViewPermission
} from "../utils/authorization";
import { getAuthenticatedUserSnapshot, getStoredAuthValue, getStoredEmployeeId, getStoredUserId } from "../utils/authStorage";
import { TEAM_DAY_OPTIONS, TEAM_REPORTING_DAY_OPTIONS } from "./teamsData";
import { normalizeWeeklyOffDays } from "./weeklyOffDays";
import {
  buildMemberOverridePayload,
  buildAddMembersPayload,
  buildUpdateReportingDaysPayload,
  buildUpdateTeamPayload,
  extractApiErrorMessage,
  firstNonEmpty,
  normalizeCollection,
  normalizeEmployeeRecord,
  normalizeReportingDays,
  resolveLoggedInEmployee,
  normalizeTeamRecord,
  toNumberId
} from "./teamUtils";

const TEAM_MEMBER_REFRESH_INTERVAL_MS = 30_000;

const normalizeLookupId = (value) => String(value ?? "").trim();
const getWeekMonday = (value) => startOfWeek(value, { weekStartsOn: 1 });
const getWeekDateValue = (value) => format(getWeekMonday(value), "yyyy-MM-dd");
const getReportingTimelineOptions = () => {
  const currentWeek = getWeekMonday(new Date());
  return [
    ...Array.from({ length: 6 }, (_, index) => {
      const start = addWeeks(currentWeek, index);
      const end = addDays(start, 4);
      const range = `${format(start, "d MMM yyyy")} – ${format(end, "d MMM yyyy")}`;
      const label = index === 0
        ? `This Week (${range})`
        : index === 1
          ? `Next Week (${range})`
          : `Week of ${range}`;
      return { value: getWeekDateValue(start), label, start, end };
    }),
    { value: "default", label: "All Future Weeks (Permanent Default)", start: null, end: null }
  ];
};
const teamIdOfMember = (member) => normalizeLookupId(member?.teamId ?? member?.team_Id ?? member?.teamID ?? member?.TeamId ?? member?.raw?.teamId ?? member?.raw?.team_Id);
const explicitEmployeeIdentifier = (record) => {
  const queue = record && typeof record === "object" && !Array.isArray(record) ? [record] : [];
  const seen = new Set();
  const identifiers = [];
  const nestedKeys = ["employee", "Employee", "employeeDetails", "EmployeeDetails", "employeeFullDetail", "EmployeeFullDetail", "profile", "data"];
  for (let index = 0; index < queue.length; index += 1) {
    const source = queue[index];
    if (!source || typeof source !== "object" || Array.isArray(source) || seen.has(source)) continue;
    seen.add(source);
    identifiers.push(source.employeeId, source.employee_Id, source.employeeID, source.EmployeeId, source.EmployeeID, source.Employee_Id);
    for (const key of nestedKeys) {
      const nested = source[key];
      if (nested && typeof nested === "object" && !Array.isArray(nested)) queue.push(nested);
    }
  }
  return firstNonEmpty(...identifiers);
};

const findMatchingTeamMember = (members = [], sourceMember = {}) => {
  const targetTeamMemberId = normalizeLookupId(
    sourceMember.teamMemberId ?? sourceMember.id
  );
  const targetEmployeeId = normalizeLookupId(sourceMember.employeeId ?? sourceMember.employeeCode);
  const targetUserId = normalizeLookupId(sourceMember.userId);
  const targetEmployeeFallbackId = normalizeLookupId(
    sourceMember.employee?.id ??
    sourceMember.employee?.employeeId ??
    sourceMember.employee?.userId
  );

  return (
    members.find((member) => {
      const memberTeamMemberId = normalizeLookupId(member.teamMemberId ?? member.id);
      const memberEmployeeId = normalizeLookupId(member.employeeId);
      const memberEmployeeCode = normalizeLookupId(member.employeeCode ?? member.EmployeeCode ?? member.employee_code ?? member.empCode ?? member.employee?.employeeCode ?? member.employee?.EmployeeCode);
      const memberUserId = normalizeLookupId(member.userId);
      const memberEmployeeFallbackId = normalizeLookupId(
        member.employee?.id ?? member.employee?.employeeId ?? member.employee?.userId
      );

      return (
        (targetTeamMemberId && memberTeamMemberId === targetTeamMemberId) ||
        (targetEmployeeId && memberEmployeeId === targetEmployeeId) ||
        (targetEmployeeId && memberEmployeeCode === targetEmployeeId) ||
        (targetUserId && memberUserId === targetUserId) ||
        (targetEmployeeFallbackId &&
          memberEmployeeFallbackId === targetEmployeeFallbackId)
      );
    }) || null
  );
};

const areDayListsEqual = (leftDays = [], rightDays = []) => {
  const left = normalizeReportingDays(leftDays)
    .sort((leftDay, rightDay) => TEAM_DAY_OPTIONS.indexOf(leftDay) - TEAM_DAY_OPTIONS.indexOf(rightDay))
    .join("|");
  const right = normalizeReportingDays(rightDays)
    .sort((leftDay, rightDay) => TEAM_DAY_OPTIONS.indexOf(leftDay) - TEAM_DAY_OPTIONS.indexOf(rightDay))
    .join("|");

  return left === right;
};

const logOverrideDebug = (...args) => {
  if (import.meta.env.DEV) {
    console.log(...args);
  }
};

const normalizeShiftOption = (shift = {}) => ({
  shiftId: toNumberId(shift.shiftId ?? shift.shift_Id ?? shift.id),
  shiftName: String(shift.shiftName ?? shift.name ?? "").trim(),
  shiftCode: String(shift.shiftCode ?? shift.shift_Code ?? shift.code ?? "").trim(),
  startTime: String(shift.startTime ?? shift.start_Time ?? "").trim(),
  endTime: String(shift.endTime ?? shift.end_Time ?? "").trim(),
  isActive: shift.isActive ?? shift.IsActive
});

const normalizeTeamResponse = (payload) => {
  const candidates = [
    payload,
    payload?.team,
    payload?.Team,
    payload?.data,
    payload?.result,
    payload?.data?.team,
    payload?.data?.Team,
    payload?.data?.data,
    payload?.data?.result,
    ...normalizeCollection(payload)
  ].filter(Boolean);
  for (const candidate of candidates) {
    const normalized = normalizeTeamRecord(candidate);
    if (normalized && (normalized.teamId != null || normalized.members?.length)) return normalized;
  }
  return null;
};

const findTeamInAdminList = (payload, teamId) => {
  const selectedId = normalizeLookupId(teamId);
  const record = normalizeCollection(payload).find((candidate) =>
    normalizeLookupId(candidate?.teamId ?? candidate?.team_Id ?? candidate?.teamID) === selectedId
  );
  return record ? normalizeTeamRecord(record) : null;
};

const getReportingDatesForWeek = (records, weekStart) => {
  const start = getWeekDateValue(weekStart);
  const end = format(addDays(getWeekMonday(weekStart), 6), "yyyy-MM-dd");
  const dayAliases = new Map([
    ["mon", "Mon"], ["monday", "Mon"], ["tue", "Tue"], ["tues", "Tue"], ["tuesday", "Tue"],
    ["wed", "Wed"], ["wednesday", "Wed"], ["thu", "Thu"], ["thur", "Thu"], ["thurs", "Thu"], ["thursday", "Thu"],
    ["fri", "Fri"], ["friday", "Fri"], ["sat", "Sat"], ["saturday", "Sat"], ["sun", "Sun"], ["sunday", "Sun"]
  ]);
  return normalizeCollection(records).flatMap((record) => {
    const day = dayAliases.get(String(record?.dayName ?? "").trim().toLowerCase());
    if (!day) return [];
    const effectiveFrom = typeof record.effectiveFrom === "string" ? record.effectiveFrom.slice(0, 10) : "";
    const effectiveTo = typeof record.effectiveTo === "string" ? record.effectiveTo.slice(0, 10) : "";
    return normalizeCollection(record.actualDates)
      .map((value) => typeof value === "string" ? value.slice(0, 10) : "")
      .filter((date) => /^\d{4}-\d{2}-\d{2}$/.test(date) && date >= start && date <= end &&
        (!effectiveFrom || date >= effectiveFrom) && (!effectiveTo || date <= effectiveTo))
      .map((date) => ({ day, date }));
  }).sort((left, right) => left.date.localeCompare(right.date));
};

function TeamDetails({ mode = "management" }) {
  const params = useParams();
  const navigate = useNavigate();
  const location = useLocation();
  const isMyTeamMode = mode === "my-team";
  const teamId = isMyTeamMode ? null : params.teamId;

  const [team, setTeam] = useState(() => {
    return null;
  });
  const [employeeProfile, setEmployeeProfile] = useState(null);
  const employeeProfileLookupAttempted = useRef(false);
  const backgroundTeamRefreshInFlight = useRef(null);
  const rosterRequestId = useRef(0);
  const rosterRequestController = useRef(null);
  const reportingScheduleRequestId = useRef(0);
  const reportingScheduleController = useRef(null);
  const reportingSaveInFlight = useRef(false);
  const suppressReportingSaveRefresh = useRef(false);
  const selectedRosterWeekRef = useRef(getWeekMonday(new Date()));
  const [isLoading, setIsLoading] = useState(true);
  const [selectedRosterWeek, setSelectedRosterWeek] = useState(() =>
    selectedRosterWeekRef.current
  );
  const [isLoadingRosterWeek, setIsLoadingRosterWeek] = useState(false);
  const [rosterWeekError, setRosterWeekError] = useState("");
  const [isEditingReportingDays, setIsEditingReportingDays] = useState(false);
  const [draftReportingDays, setDraftReportingDays] = useState([
    ...TEAM_REPORTING_DAY_OPTIONS
  ]);
  const [reportingTimelineOptions] = useState(getReportingTimelineOptions);
  const [selectedReportingTimeline, setSelectedReportingTimeline] = useState(() =>
    getWeekDateValue(new Date())
  );
  const [isLoadingReportingSchedule, setIsLoadingReportingSchedule] = useState(false);
  const [reportingScheduleError, setReportingScheduleError] = useState("");
  const [overrideMember, setOverrideMember] = useState(null);
  const [isOverrideOpen, setIsOverrideOpen] = useState(false);
  const [isEditTeamOpen, setIsEditTeamOpen] = useState(false);
  const [isDeleteTeamOpen, setIsDeleteTeamOpen] = useState(false);
  const [removeMember, setRemoveMember] = useState(null);
  const [isSavingTeam, setIsSavingTeam] = useState(false);
  const [isSavingReportingDays, setIsSavingReportingDays] = useState(false);
  const [isAssignShiftOpen, setIsAssignShiftOpen] = useState(false);
  const [isAssignWeekendsOpen, setIsAssignWeekendsOpen] = useState(false);
  const [isCreateShiftOpen, setIsCreateShiftOpen] = useState(false);
  const [availableShifts, setAvailableShifts] = useState([]);
  const [isLoadingShifts, setIsLoadingShifts] = useState(false);
  const [isSavingShift, setIsSavingShift] = useState(false);
  const createShiftRequestInFlight = useRef(false);
  const [deletingShiftId, setDeletingShiftId] = useState(null);
  const deleteShiftRequestInFlight = useRef(false);
  const [shiftChangeMember, setShiftChangeMember] = useState(null);
  const [shiftSwapMember, setShiftSwapMember] = useState(null);
  const [shiftSwapMembers, setShiftSwapMembers] = useState([]);
  const [isLoadingSwapMembers, setIsLoadingSwapMembers] = useState(false);
  const [isLoadingEmployeeProfile, setIsLoadingEmployeeProfile] = useState(false);
  const [employeeProfileLoadError, setEmployeeProfileLoadError] = useState("");
  const [isSavingShiftRequest, setIsSavingShiftRequest] = useState(false);
  const [isSavingOverride, setIsSavingOverride] = useState(false);
  const [isDeletingTeam, setIsDeletingTeam] = useState(false);
  const [isRemovingMember, setIsRemovingMember] = useState(false);
  const [isAddMembersOpen, setIsAddMembersOpen] = useState(false);
  const [isAddingMembers, setIsAddingMembers] = useState(false);
  const [requestRefreshKey, setRequestRefreshKey] = useState(0);

  const [activeRequestView, setActiveRequestView] = useState(isMyTeamMode ? "swap" : "");
  const currentEmployeeId = normalizeLookupId(getStoredEmployeeId());
  const currentUserId = normalizeLookupId(getStoredUserId());
  const authSnapshot = getAuthenticatedUserSnapshot();
  const authUser = authSnapshot.user;
  const explicitEmployeeId = firstNonEmpty(
    authUser?.employeeId,
    authUser?.employee_Id,
    authUser?.employeeID,
    authUser?.EmployeeId,
    authUser?.Employee_Id,
    authUser?.employeeCode,
    authUser?.employee_code,
    authUser?.EmployeeCode,
    authSnapshot.payload?.employeeId,
    authSnapshot.payload?.employee_Id,
    authSnapshot.payload?.employeeID,
    authSnapshot.payload?.EmployeeId,
    authSnapshot.payload?.Employee_Id,
    authSnapshot.payload?.employeeCode,
    authSnapshot.payload?.employee_code,
    authSnapshot.payload?.EmployeeCode,
    getStoredAuthValue("employeeId"),
    getStoredAuthValue("employee_Id"),
    getStoredAuthValue("employeeCode"),
    getStoredAuthValue("EmployeeCode")
  );
  const currentEmployeeMember = useMemo(() => {
    const members = team?.members ?? [];
    const identity = {
      ...(authSnapshot.payload ?? {}),
      ...(authUser ?? {}),
      employeeId: explicitEmployeeId,
      userId: currentUserId || authUser?.userId || authUser?.user_Id,
      email: authUser?.email ?? authUser?.Email ?? authSnapshot.payload?.email,
      name: authUser?.name ?? authUser?.employeeName ?? authUser?.fullName ?? authUser?.displayName,
      profile: employeeProfile
    };

    if (!isMyTeamMode) return findMatchingTeamMember(members, { employeeId: currentEmployeeId, userId: currentUserId });
    const resolvedEmployee = resolveLoggedInEmployee(members, identity);
    if (resolvedEmployee) return resolvedEmployee;

    const authEmails = [
      authUser?.email, authUser?.Email, authUser?.employeeEmail, authUser?.userEmail,
      authSnapshot.payload?.email, authSnapshot.payload?.Email,
      employeeProfile?.email, employeeProfile?.Email, employeeProfile?.employeeEmail
    ].map((value) => normalizeLookupId(value).toLowerCase()).filter(Boolean);
    if (!authEmails.length) return null;
    return members.find((candidate) => [
      candidate?.email, candidate?.Email, candidate?.employeeEmail, candidate?.userEmail,
      candidate?.employee?.email, candidate?.employee?.employeeEmail,
      candidate?.raw?.email, candidate?.raw?.employee?.email
    ].some((value) => authEmails.includes(normalizeLookupId(value).toLowerCase()))) || null;
  }, [team?.members, isMyTeamMode, currentEmployeeId, currentUserId, explicitEmployeeId, authSnapshot.payload, authUser, employeeProfile]);
  const currentEmployeeCode = firstNonEmpty(
    currentEmployeeMember?.employeeCode,
    currentEmployeeMember?.EmployeeCode,
    currentEmployeeMember?.employee_code,
    currentEmployeeMember?.empCode,
    explicitEmployeeIdentifier(currentEmployeeMember?.raw),
    explicitEmployeeIdentifier(currentEmployeeMember?.employee),
    explicitEmployeeIdentifier(employeeProfile),
    explicitEmployeeIdentifier(authUser),
    explicitEmployeeIdentifier(authSnapshot.payload),
    currentEmployeeMember?.employeeId,
    currentEmployeeMember?.employee_Id,
    getStoredAuthValue("employeeId"),
    getStoredAuthValue("employee_Id"),
    getStoredAuthValue("employeeCode"),
    getStoredAuthValue("EmployeeCode")
  );
  const currentEmployeeRequestId = firstNonEmpty(
    currentEmployeeMember?.employeeId,
    currentEmployeeMember?.employee_Id,
    explicitEmployeeIdentifier(currentEmployeeMember?.raw),
    explicitEmployeeIdentifier(currentEmployeeMember?.employee),
    explicitEmployeeIdentifier(employeeProfile)
  );
  const canViewTeam = isMyTeamMode || hasViewPermission("Teams");
  const canEditTeam = !isMyTeamMode && hasEditPermission("Teams");
  const canDeleteTeam = !isMyTeamMode && hasDeletePermission("Teams");
  const isAdminUser = !isMyTeamMode && isAdmin();
  const canManageTeamMembers =
    !isMyTeamMode && (isAdminUser || canEditTeam || hasRole("hr", "humanresource"));
  const canCreateShift = isAdminUser || hasAddPermission("Shift Master");
  const canDeleteShift = isAdminUser || (!isMyTeamMode && hasDeletePermission("Shift Master"));
  const canManageShiftRequests = !isMyTeamMode && (isAdminUser || hasRole("manager"));

  useEffect(() => {
    if (
      !isMyTeamMode ||
      !team?.members?.length ||
      (currentEmployeeMember && currentEmployeeRequestId) ||
      employeeProfileLookupAttempted.current
    ) return undefined;

    employeeProfileLookupAttempted.current = true;
    let cancelled = false;
    setIsLoadingEmployeeProfile(true);
    setEmployeeProfileLoadError("");
    getMyEmployeeFullDetail({ dedupe: false })
      .then((response) => {
        if (cancelled) return;
        const profileData = response?.data;
        const employeeRecord = profileData?.employee ?? profileData?.Employee ?? profileData?.employeeDetails ?? profileData?.EmployeeDetails ?? profileData?.employeeFullDetail ?? profileData?.EmployeeFullDetail ?? profileData?.data?.employee ?? profileData?.data?.Employee ?? profileData?.data?.employeeDetails ?? profileData?.data?.employeeFullDetail ?? profileData?.data?.data ?? profileData?.data ?? profileData;
        const normalizedEmployee = normalizeEmployeeRecord(employeeRecord);
        setEmployeeProfile(normalizedEmployee && typeof employeeRecord === "object" ? { ...employeeRecord, ...normalizedEmployee } : normalizedEmployee);
      })
      .catch((error) => {
        if (cancelled) return;
        const status = error?.response?.status;
        const message = status === 401
          ? "Your session has expired. Please log in again."
          : status === 403
            ? "You are not authorized to load your employee profile."
            : extractApiErrorMessage(error, "Unable to load your employee profile. Please try again.");
        setEmployeeProfileLoadError(message);
        toastError(message);
      })
      .finally(() => { if (!cancelled) setIsLoadingEmployeeProfile(false); });

    return () => {
      cancelled = true;
      employeeProfileLookupAttempted.current = false;
    };
  }, [isMyTeamMode, team?.members, currentEmployeeMember, currentEmployeeRequestId]);

  const fetchTeam = useCallback(
    async (
      signal,
      {
        cacheTTL = 60 * 1000,
        showError = true,
        throwOnError = false,
        setLoading = true,
        clearOnError = true
      } = {}
    ) => {
      try {
        if (setLoading) {
          setIsLoading(true);
        }

        const myTeamDate = isMyTeamMode ? getWeekDateValue(selectedRosterWeekRef.current) : "";
        const res = isMyTeamMode
          ? await getMyTeam({
            signal,
            cacheTTL,
            params: { date: myTeamDate },
            dedupe: false
          })
          : await getTeamById(teamId, {
            signal,
            cacheTTL
          });

        let normalizedTeam = normalizeTeamRecord(res.data);
        if (!isMyTeamMode) {
          const teamListResponse = await getTeams({ signal, cacheTTL: 0, dedupe: false });
          const adminTeam = findTeamInAdminList(teamListResponse.data, teamId);
          if (!adminTeam) throw new Error("The selected team was not returned by the admin team list.");
          normalizedTeam = {
            ...(normalizedTeam || adminTeam),
            reportingDays: adminTeam.reportingDays,
            reportingDayRecords: adminTeam.reportingDayRecords,
            weeklyOffDays: adminTeam.weeklyOffDays,
            members: normalizedTeam?.members?.length ? normalizedTeam.members : adminTeam.members
          };
        }
        if (isMyTeamMode && myTeamDate !== getWeekDateValue(selectedRosterWeekRef.current)) {
          return null;
        }

        setTeam(normalizedTeam);
        setDraftReportingDays(
          Array.isArray(normalizedTeam?.reportingDays)
            ? [...normalizedTeam.reportingDays]
            : []
        );

        return normalizedTeam;
      } catch (error) {
        if (error?.code === "ERR_CANCELED") {
          return null;
        }

        if (clearOnError) {
          setTeam(null);
        }

        if (showError && error?.response?.status !== 404) {
          toastError(extractApiErrorMessage(error, "Unable to load team"));
        }

        if (throwOnError) {
          throw error;
        }

        return null;
      } finally {
        if (setLoading) {
          setIsLoading(false);
        }
      }
    },
    [isMyTeamMode, teamId]
  );

  useEffect(() => {
    if (!canViewTeam) {
      return undefined;
    }

    const controller = new AbortController();
    void fetchTeam(controller.signal, {
      cacheTTL: isMyTeamMode ? 0 : 60 * 1000
    }).catch(() => { });

    return () => controller.abort();
  }, [canViewTeam, fetchTeam, isMyTeamMode]);

  useEffect(() => {
    if (!team) {
      return;
    }

    setDraftReportingDays(
      Array.isArray(team.reportingDays) ? [...team.reportingDays] : []
    );
  }, [team]);

  const summary = useMemo(() => {
    if (!team) {
      return null;
    }

    return {
      totalMembers: team.memberCount || team.members?.length || 0,
      reportingDays: Array.isArray(team.reportingDays) ? team.reportingDays : []
    };
  }, [team]);

  const selectedWeekReportingDates = useMemo(
    () => {
      if (!team || normalizeLookupId(team.teamId) !== normalizeLookupId(teamId)) return [];
      return getReportingDatesForWeek(team.reportingDayRecords, selectedRosterWeek);
    },
    [selectedRosterWeek, team, teamId]
  );

  const selectedWeekReportingDays = useMemo(
    () => TEAM_REPORTING_DAY_OPTIONS.filter((day) =>
      selectedWeekReportingDates.some((item) => item.day === day)
    ),
    [selectedWeekReportingDates]
  );

  const refreshTeam = useCallback(async () => {
    if (backgroundTeamRefreshInFlight.current) {
      return backgroundTeamRefreshInFlight.current;
    }

    const refreshPromise = fetchTeam(undefined, {
      cacheTTL: 0,
      showError: false,
      throwOnError: true,
      setLoading: false,
      clearOnError: false
    });

    backgroundTeamRefreshInFlight.current = refreshPromise;
    try {
      return await refreshPromise;
    } finally {
      if (backgroundTeamRefreshInFlight.current === refreshPromise) {
        backgroundTeamRefreshInFlight.current = null;
      }
    }
  }, [fetchTeam]);

  const loadRosterWeek = useCallback(async (week, { currentWeek = false } = {}) => {
    const requestId = rosterRequestId.current + 1;
    rosterRequestId.current = requestId;
    rosterRequestController.current?.abort();

    const controller = new AbortController();
    rosterRequestController.current = controller;
    const weekStart = getWeekMonday(week);
    selectedRosterWeekRef.current = weekStart;
    setSelectedRosterWeek(weekStart);
    setRosterWeekError("");
    setIsLoadingRosterWeek(true);

    try {
      const selectedTeamId = isMyTeamMode ? team?.teamId : teamId;
      if (selectedTeamId == null) {
        throw new Error("Your assigned team could not be identified.");
      }

      const response = isMyTeamMode
        ? await getMyTeam({
          signal: controller.signal,
          cacheTTL: 0,
          dedupe: false,
          params: { date: getWeekDateValue(weekStart) }
        })
        : await getTeamById(selectedTeamId, {
          signal: controller.signal,
          cacheTTL: 0,
          ...(currentWeek ? {} : { params: { date: getWeekDateValue(weekStart) } })
        });
      if (requestId !== rosterRequestId.current) return null;

      const weeklyTeam = normalizeTeamResponse(response.data);
      if (!weeklyTeam) {
        throw new Error("The team details response was empty.");
      }

      const adminTeam = isMyTeamMode
        ? null
        : findTeamInAdminList((await getTeams({ signal: controller.signal, cacheTTL: 0, dedupe: false })).data, selectedTeamId);
      if (requestId !== rosterRequestId.current) return null;
      if (!isMyTeamMode && !adminTeam) throw new Error("The selected team was not returned by the admin team list.");

      const normalizedTeam = isMyTeamMode
        ? {
          ...weeklyTeam,
          teamNumber: weeklyTeam.teamNumber || team?.teamNumber,
          teamName: weeklyTeam.teamName || team?.teamName
        }
        : {
          ...weeklyTeam,
          reportingDays: adminTeam.reportingDays,
          reportingDayRecords: adminTeam.reportingDayRecords,
          weeklyOffDays: adminTeam.weeklyOffDays,
          members: weeklyTeam.members?.length ? weeklyTeam.members : adminTeam.members
        };

      setTeam(normalizedTeam);
      setDraftReportingDays([...normalizedTeam.reportingDays]);
      return normalizedTeam;
    } catch (error) {
      if (error?.code === "ERR_CANCELED" || requestId !== rosterRequestId.current) {
        return null;
      }

      setRosterWeekError(
        extractApiErrorMessage(error, "Unable to load members for the selected week.")
      );
      return null;
    } finally {
      if (requestId === rosterRequestId.current) {
        setIsLoadingRosterWeek(false);
        rosterRequestController.current = null;
      }
    }
  }, [isMyTeamMode, team?.teamId, team?.teamName, team?.teamNumber, teamId]);

  const loadReportingSchedule = useCallback(async (timelineValue) => {
    const requestId = reportingScheduleRequestId.current + 1;
    reportingScheduleRequestId.current = requestId;
    reportingScheduleController.current?.abort();

    const controller = new AbortController();
    reportingScheduleController.current = controller;
    setSelectedReportingTimeline(timelineValue);
    setReportingScheduleError("");
    setIsLoadingReportingSchedule(true);

    try {
      const response = await getTeamById(teamId, {
        signal: controller.signal,
        cacheTTL: 0,
        ...(timelineValue === "default"
          ? {}
          : { params: { date: timelineValue } })
      });
      if (requestId !== reportingScheduleRequestId.current) return;

      const normalizedTeam = normalizeTeamResponse(response.data);
      if (!normalizedTeam) {
        throw new Error("The reporting-days response was empty.");
      }

      setDraftReportingDays(
        TEAM_REPORTING_DAY_OPTIONS.filter((day) =>
          normalizedTeam.reportingDays.includes(day)
        )
      );
    } catch (error) {
      if (error?.code === "ERR_CANCELED" || requestId !== reportingScheduleRequestId.current) {
        return;
      }

      setReportingScheduleError(
        extractApiErrorMessage(error, "Unable to load reporting days for this timeline.")
      );
    } finally {
      if (requestId === reportingScheduleRequestId.current) {
        setIsLoadingReportingSchedule(false);
        reportingScheduleController.current = null;
      }
    }
  }, [teamId]);

  useEffect(() => () => {
    rosterRequestController.current?.abort();
    reportingScheduleController.current?.abort();
  }, []);

  useEffect(() => {
    if (!isMyTeamMode || !canViewTeam) return undefined;

    const refetchQuietly = () => {
      if (document.visibilityState === "hidden") return;
      void refreshTeam().catch(() => { });
    };
    const unsubscribe = subscribeToTeamDataChanges(refetchQuietly);
    const onVisibilityChange = () => {
      if (document.visibilityState === "visible") refetchQuietly();
    };
    const intervalId = window.setInterval(refetchQuietly, TEAM_MEMBER_REFRESH_INTERVAL_MS);

    window.addEventListener("focus", refetchQuietly);
    window.addEventListener("online", refetchQuietly);
    document.addEventListener("visibilitychange", onVisibilityChange);

    return () => {
      unsubscribe();
      window.clearInterval(intervalId);
      window.removeEventListener("focus", refetchQuietly);
      window.removeEventListener("online", refetchQuietly);
      document.removeEventListener("visibilitychange", onVisibilityChange);
    };
  }, [canViewTeam, isMyTeamMode, refreshTeam]);

  useEffect(() => {
    if (isMyTeamMode || !canViewTeam || teamId == null) return undefined;

    const refreshAfterTeamUpdate = (detail = {}) => {
      if (detail.reason === "reporting-days-updated" && suppressReportingSaveRefresh.current) return;

      const changedTeamIds = [detail.teamId, ...(detail.teamIds || [])]
        .filter((id) => id !== undefined && id !== null)
        .map(String);
      if (changedTeamIds.length > 0 && !changedTeamIds.includes(String(teamId))) return;

      void refreshTeam().catch(() => { });
      void loadRosterWeek(selectedRosterWeekRef.current, {
        currentWeek: getWeekDateValue(selectedRosterWeekRef.current) === getWeekDateValue(new Date())
      });
      if (isEditingReportingDays) {
        void loadReportingSchedule(selectedReportingTimeline);
      }
    };

    return subscribeToTeamDataChanges(refreshAfterTeamUpdate);
  }, [
    canViewTeam,
    isEditingReportingDays,
    isMyTeamMode,
    loadReportingSchedule,
    loadRosterWeek,
    refreshTeam,
    selectedReportingTimeline,
    teamId
  ]);

  const handleToggleReportingDay = (day) => {
    if (isLoadingReportingSchedule || isSavingReportingDays) return;
    setDraftReportingDays((current) => {
      const isSelected = current.includes(day);
      return isSelected ? current.filter((item) => item !== day) : [...current, day];
    });
  };

  const handleSaveReportingDays = async () => {
    if (reportingSaveInFlight.current || isLoadingReportingSchedule) return;
    reportingSaveInFlight.current = true;
    setIsSavingReportingDays(true);

    try {
      const selectedTimeline = reportingTimelineOptions.find(
        (option) => option.value === selectedReportingTimeline
      );
      if (!selectedTimeline) {
        throw new Error("Select a valid reporting-days timeline.");
      }

      const isDefaultAllWeeks = selectedTimeline.value === "default";
      const payload = buildUpdateReportingDaysPayload(
        team.teamId,
        draftReportingDays,
        {
          weekStartDate: isDefaultAllWeeks
            ? null
            : `${format(selectedTimeline.start, "yyyy-MM-dd")}T00:00:00.000Z`,
          weekEndDate: isDefaultAllWeeks
            ? null
            : `${format(selectedTimeline.end, "yyyy-MM-dd")}T00:00:00.000Z`,
          isDefaultAllWeeks
        }
      );
      const response = await updateTeamReportingDays(payload);
      if (
        response.data?.success === false ||
        response.data?.data?.success === false
      ) {
        throw new Error(
          response.data?.message ||
            response.data?.data?.message ||
            "The server did not confirm the reporting-days update."
        );
      }

      setIsEditingReportingDays(false);
      reportingScheduleController.current?.abort();
      const refreshedTeam = await loadRosterWeek(selectedRosterWeek, {
        currentWeek: getWeekDateValue(selectedRosterWeek) === getWeekDateValue(new Date())
      });
      suppressReportingSaveRefresh.current = true;
      notifyTeamDataChanged({ teamId: team.teamId, reason: "reporting-days-updated" });
      queueMicrotask(() => { suppressReportingSaveRefresh.current = false; });

      if (!refreshedTeam) {
        toastError("Reporting days were saved, but the selected week's schedule could not be refreshed.");
        return;
      }

      const verificationWeek = selectedTimeline.value === "default"
        ? selectedRosterWeek
        : selectedTimeline.start;
      const returnedDates = getReportingDatesForWeek(
        refreshedTeam.reportingDayRecords,
        verificationWeek
      );
      const returnedDays = new Set(returnedDates.map(({ day }) => day));
      const missingDays = payload.reportingDays.filter((day) => !returnedDays.has(day));
      if (!isDefaultAllWeeks && missingDays.length > 0) {
        toastError(
          `Save request succeeded, but the refreshed team data did not include dates for: ${missingDays.join(", ")}.`
        );
        return;
      }

      toastSuccess(
        `Reporting days updated: ${payload.reportingDays.join(", ") || "none"}`
      );
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to update reporting days"));
    } finally {
      reportingSaveInFlight.current = false;
      setIsSavingReportingDays(false);
    }
  };

  const handleOpenReportingDays = () => {
    const currentWeek = getWeekDateValue(selectedRosterWeek);
    setIsEditingReportingDays(true);
    setDraftReportingDays([]);
    void loadReportingSchedule(currentWeek);
  };

  const handleCancelReportingDays = () => {
    reportingScheduleRequestId.current += 1;
    reportingScheduleController.current?.abort();
    reportingScheduleController.current = null;
    setIsLoadingReportingSchedule(false);
    setReportingScheduleError("");
    setDraftReportingDays([...team.reportingDays]);
    setIsEditingReportingDays(false);
  };

  const handleOpenOverride = async (member) => {
    setOverrideMember(member);
    setIsOverrideOpen(true);
    setIsLoadingShifts(true);
    try {
      await loadActiveShifts();
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to load active shifts"));
    } finally {
      setIsLoadingShifts(false);
    }
  };

  const handleOpenAssignShift = async () => {
    setIsAssignShiftOpen(true);
    setIsLoadingShifts(true);

    try {
      await loadActiveShifts();
    } catch (error) {
      setAvailableShifts([]);
      toastError(extractApiErrorMessage(error, "Unable to load active shifts"));
    } finally {
      setIsLoadingShifts(false);
    }
  };

  const handleAssignShift = async (shiftId) => {
    if (!team || !shiftId) return;

    setIsSavingShift(true);

    try {
      await updateTeam(
        buildUpdateTeamPayload({
          teamId: team.teamId,
          teamNumber: team.teamNumber,
          teamName: team.teamName,
          projectId: team.projectId,
          reportingManagerId: team.reportingManagerId,
          engagementType: team.engagementType,
          reportingDays: team.reportingDays,
          shiftId,
          employeeIds: (team.members || []).map((member) => member.employeeId).filter(Boolean)
        })
      );
      notifyTeamDataChanged({ teamId: team.teamId, reason: "team-shift-assigned" });
      toastSuccess("Team shift assigned");
      setIsAssignShiftOpen(false);
      await refreshTeam();
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to assign team shift"));
    } finally {
      setIsSavingShift(false);
    }
  };

  const handleCreateShift = async (shift) => {
    if (createShiftRequestInFlight.current) return false;
    createShiftRequestInFlight.current = true;
    setIsSavingShift(true);
    try {
      await createHrmsSettingsRecord(shiftModulesConfig.shiftMaster, {
        ...shift,
      });
      notifyTeamDataChanged({ teamId: team?.teamId, reason: "shift-created" });
      toastSuccess("Shift created successfully.");
      setIsCreateShiftOpen(false);
      try {
        await loadActiveShifts();
      } catch (refreshError) {
        toastError(extractApiErrorMessage(refreshError, "Shift was created, but the shift list could not be refreshed"));
      }
      return true;
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to create shift"));
      return false;
    } finally {
      createShiftRequestInFlight.current = false;
      setIsSavingShift(false);
    }
  };

  const handleDeleteShift = async (shift) => {
    const shiftId = shift?.shiftId;
    if (shiftId == null || deleteShiftRequestInFlight.current) return false;

    deleteShiftRequestInFlight.current = true;
    setDeletingShiftId(String(shiftId));
    setIsSavingShift(true);
    try {
      const deleteResponse = await deleteHrmsSettingsRecord(shiftModulesConfig.shiftMaster, shiftId);
      notifyTeamDataChanged({ teamId: team?.teamId, reason: "shift-deleted" });
      let refreshedShifts;
      try {
        refreshedShifts = await loadActiveShifts();
      } catch (refreshError) {
        if (import.meta.env.DEV) {
          console.error("Shift DELETE succeeded but fresh GET /Shift failed", {
            shiftId,
            deleteStatus: deleteResponse?.status,
            deleteResponse: deleteResponse?.data,
            refreshError
          });
        }
        toastError(extractApiErrorMessage(refreshError, "Unable to verify the shift deletion against the refreshed shift list"));
        return false;
      }

      const stillAssignable = refreshedShifts.some((item) => String(item.shiftId) === String(shiftId));
      if (stillAssignable) {
        if (import.meta.env.DEV) {
          console.error("Shift DELETE returned success but fresh GET /Shift still contains the active shift", {
            shiftId,
            deleteStatus: deleteResponse?.status,
            deleteResponse: deleteResponse?.data,
            refreshedShift: refreshedShifts.find((item) => String(item.shiftId) === String(shiftId))
          });
        }
        toastError("The delete request succeeded, but a fresh GET /Shift still returns this active shift. Check the backend delete persistence and active-shift filtering.");
        return false;
      }

      toastSuccess("Shift deleted successfully.");
      try {
        await refreshTeam();
      } catch (refreshError) {
        toastError(extractApiErrorMessage(refreshError, "Shift was deleted, but the team details could not be refreshed"));
      }
      return true;
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to delete shift"));
      return false;
    } finally {
      deleteShiftRequestInFlight.current = false;
      setDeletingShiftId(null);
      setIsSavingShift(false);
    }
  };

  const loadActiveShifts = async () => {
    const shifts = await listHrmsSettings(shiftModulesConfig.shiftMaster, {}, { cacheTTL: 0 });
    const normalizedShifts = shifts
      .map(normalizeShiftOption)
      .filter((shift) => shift.shiftId != null && shift.isActive !== false);
    setAvailableShifts(normalizedShifts);
    return normalizedShifts;
  };

  const handleLoadMemberShifts = async () => {
    if (availableShifts.length > 0) return availableShifts;
    setIsLoadingShifts(true);
    try {
      return await loadActiveShifts();
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to load active shifts"));
      return [];
    } finally {
      setIsLoadingShifts(false);
    }
  };

  const handleAssignMemberShift = async (member, shift) => {
    const employeeId = firstNonEmpty(member?.employee_Id, member?.employeeId, member?.employee?.employeeId);
    if (!employeeId || shift?.shiftId == null) {
      toastError("Unable to identify the employee or shift");
      return false;
    }

    const now = new Date();
    const effectiveFrom = `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
    try {
      await createHrmsSettingsRecord(shiftModulesConfig.employeeShift, {
        employee_Id: employeeId,
        shiftId: shift.shiftId,
        effectiveFrom
      });
      const assignedShift = {
        shiftId: shift.shiftId,
        shiftName: shift.shiftName,
        startTime: shift.startTime,
        endTime: shift.endTime
      };
      setTeam((current) => current ? {
        ...current,
        members: (current.members || []).map((item) =>
          String(item.employee_Id ?? item.employeeId ?? "") === String(employeeId)
            ? { ...item, shift: assignedShift, shiftName: assignedShift.shiftName, hasShiftOverride: true, shiftUnassigned: false, isTemporaryShift: false, shiftEffectiveTo: null, effectiveTo: null }
            : item
        )
      } : current);
      toastSuccess("Shift assigned successfully.");
      return true;
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to assign shift"));
      return false;
    }
  };

  const handleUnassignMemberShift = async (member) => {
    const employeeId = firstNonEmpty(member?.employee_Id, member?.employeeId, member?.employee?.employeeId);
    if (!employeeId) {
      toastError("Unable to identify the employee");
      return false;
    }

    try {
      await deleteHrmsSettingsRecord(shiftModulesConfig.employeeShift, employeeId);
      setTeam((current) => current ? {
        ...current,
        members: (current.members || []).map((item) =>
          String(item.employee_Id ?? item.employeeId ?? "") === String(employeeId)
            ? { ...item, shift: null, shiftName: "", hasShiftOverride: false, shiftUnassigned: true, isTemporaryShift: false, shiftEffectiveTo: null, effectiveTo: null }
            : item
        )
      } : current);
      toastSuccess("Shift unassigned successfully.");
      return true;
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to unassign shift"));
      return false;
    }
  };

  const handleOpenShiftChange = async (member = currentEmployeeMember) => {
    if (isMyTeamMode && (!currentEmployeeMember || member !== currentEmployeeMember)) return;
    if (!currentEmployeeCode) {
      toastError("Unable to identify the signed-in employee");
      return;
    }
    const modalMember = isMyTeamMode ? currentEmployeeMember : member;
    if (!modalMember) {
      toastError("Unable to identify the signed-in employee");
      return;
    }
    setShiftChangeMember(modalMember);
    setIsLoadingShifts(true);
    try {
      await loadActiveShifts();
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to load active shifts"));
    } finally {
      setIsLoadingShifts(false);
    }
  };

  const handleOpenShiftSwap = async (member) => {
    if (isMyTeamMode && currentEmployeeMember && member !== currentEmployeeMember) return;
    const modalMember = isMyTeamMode ? currentEmployeeMember || member : member;
    if (!modalMember) return;
    setShiftSwapMember(modalMember);
    setShiftSwapMembers([]);
    setIsLoadingSwapMembers(true);
    setIsLoadingShifts(true);
    const rosterRequest = (async () => {
      const currentTeamId = team?.teamId ?? team?.id;
      if (currentTeamId == null) return team?.members ?? [];
      try {
        const response = await getTeamById(currentTeamId, { cacheTTL: 0, dedupe: false });
        const detailedTeam = normalizeTeamResponse(response?.data);
        return detailedTeam?.members?.length ? detailedTeam.members : team?.members ?? [];
      } catch {
        return team?.members ?? [];
      }
    })();
    const [rosterResult, shiftsResult] = await Promise.allSettled([rosterRequest, loadActiveShifts()]);
    const roster = rosterResult.status === "fulfilled" && Array.isArray(rosterResult.value) ? rosterResult.value : team?.members ?? [];
    setShiftSwapMembers(roster);
    if (roster.length <= 1 && team?.members?.length > roster.length) setShiftSwapMembers(team.members);
    if (shiftsResult.status === "rejected") toastError(extractApiErrorMessage(shiftsResult.reason, "Unable to load shift information"));
    setIsLoadingSwapMembers(false);
    setIsLoadingShifts(false);
  };

  const handleSubmitShiftChange = async (form) => {
    if (!shiftChangeMember) return;
    const employeeId = isMyTeamMode
      ? currentEmployeeCode
      : normalizeLookupId(
        shiftChangeMember.employeeId ?? shiftChangeMember.employee_Id ?? shiftChangeMember.id
      );
    const requesterShiftMember = isMyTeamMode ? currentEmployeeMember : shiftChangeMember;
    if (!requesterShiftMember) {
      throw new Error("Request could not be created because the requesting employee could not be identified.");
    }
    const rawCurrentShiftId = requesterShiftMember.currentShiftId ?? requesterShiftMember.shiftId ?? requesterShiftMember.currentShift?.shiftId ?? requesterShiftMember.shift?.shiftId;
    const rawCurrentShiftName = (typeof requesterShiftMember.currentShift === "string" ? requesterShiftMember.currentShift : requesterShiftMember.currentShift?.shiftName)
      ?? (typeof requesterShiftMember.shift === "string" ? requesterShiftMember.shift : requesterShiftMember.shift?.shiftName)
      ?? requesterShiftMember.currentShiftName ?? requesterShiftMember.shiftName;
    const currentShiftFromMaster = availableShifts.find((shift) => String(shift.shiftId) === String(rawCurrentShiftId))
      ?? availableShifts.find((shift) => String(shift.shiftName ?? "").toLowerCase().replace(/[^a-z]/g, "") === String(rawCurrentShiftName ?? "").toLowerCase().replace(/[^a-z]/g, ""));
    const currentShiftId = toNumberId(rawCurrentShiftId ?? currentShiftFromMaster?.shiftId ?? team?.shiftId);
    const requestedShiftId = toNumberId(form.requestedShiftId);

    if (!employeeId || !currentShiftId || !requestedShiftId || currentShiftId === requestedShiftId || !form.effectiveFrom || (!form.isPermanent && !form.effectiveTo)) {
      throw new Error("Complete the dates and choose a new shift before submitting.");
    }
    if (!form.isPermanent && form.effectiveTo < form.effectiveFrom) {
      throw new Error("To date must be on or after the from date.");
    }
    const payload = {
      employeeId,
      currentShiftId,
      requestedShiftId,
      effectiveFrom: form.effectiveFrom,
      effectiveTo: form.isPermanent ? null : form.effectiveTo,
      isPermanent: Boolean(form.isPermanent),
      reason: String(form.reason ?? "").trim()
    };

    setIsSavingShiftRequest(true);
    try {
      // ShiftChangeRequest is the existing admin-approval workflow; the backend applies the shift after approval.
      if (import.meta.env.DEV) console.debug("POST /api/ShiftChangeRequest payload:", payload);
      await createShiftChangeRequest(payload);
      toastSuccess("Shift change request submitted successfully");
      if (isMyTeamMode) setActiveRequestView("change");
      setRequestRefreshKey((value) => value + 1);
      await refreshTeam().catch(() => { });
      setShiftChangeMember(null);
      return { ok: true };
    } catch (error) {
      const message = getApiErrorMessage(error, "Unable to submit shift change request.");
      if (error?.response?.status === 409 || /already exists|already decided/i.test(message)) {
        setRequestRefreshKey((value) => value + 1);
        toastInfo("Your shift change request status was refreshed.");
        return { synchronized: true };
      }
      throw error;
    } finally {
      setIsSavingShiftRequest(false);
    }
  };

  const handleSubmitShiftSwap = async (form) => {
    if (!shiftSwapMember) return;
    const targetEmployeeId = String(form.toEmployeeId ?? "").trim();
    const fromEmployeeId = isMyTeamMode
      ? currentEmployeeRequestId
      : normalizeLookupId(
        shiftSwapMember.employeeId ?? shiftSwapMember.employee_Id
      );

    if (!fromEmployeeId || !currentEmployeeMember) {
      throw new Error("Unable to identify the logged-in employee.");
    }
    const swapRoster = [...shiftSwapMembers, ...(team?.members ?? [])];
    const targetMember = swapRoster.find((candidate) => [candidate?.employeeId, candidate?.employee_Id, candidate?.employee?.employeeId, candidate?.employee?.employee_Id, candidate?.raw?.employeeId, candidate?.raw?.employee_Id].some((value) => normalizeLookupId(value) === targetEmployeeId));
    if (!targetEmployeeId || !targetMember) throw new Error("The selected employee could not be found.");
    if (fromEmployeeId.toLowerCase() === targetEmployeeId.toLowerCase()) throw new Error("You cannot request a shift swap with yourself.");
    const requesterTeamId = teamIdOfMember(currentEmployeeMember) || normalizeLookupId(team?.teamId ?? team?.id);
    const targetTeamId = teamIdOfMember(targetMember);
    if (!requesterTeamId || !targetTeamId || requesterTeamId !== targetTeamId) {
      throw new Error("Shift swap is allowed only between employees in the same team.");
    }
    if (!form.shiftDate || !form.shiftId) throw new Error("Choose a requested shift and date before submitting.");

    setIsSavingShiftRequest(true);
    try {
      // The existing ShiftSwap API owns technology compatibility and approval-stage validation; no frontend rule/API is defined here.
      await createSwap({
        fromEmployeeId,
        toEmployeeId: targetEmployeeId,
        shiftDate: form.shiftDate,
        shiftId: toNumberId(form.shiftId),
        reason: String(form.reason ?? "").trim() || null
      });
      toastSuccess("Shift swap request submitted successfully");
      setShiftSwapMember(null);
      if (isMyTeamMode) setActiveRequestView("swap");
      setRequestRefreshKey((value) => value + 1);
      await refreshTeam().catch(() => { });
    } finally {
      setIsSavingShiftRequest(false);
    }
  };

  const handleEditTeam = () => {
    setIsEditTeamOpen(true);
  };

  const handleDeleteTeam = () => {
    setIsDeleteTeamOpen(true);
  };

  const handleRemoveMember = (member) => {
    setRemoveMember(member);
  };

  const handleSaveOverride = async (form) => {
    if (!team || !overrideMember) {
      return null;
    }

    setIsSavingOverride(true);

    try {
      const payload = buildMemberOverridePayload(team.teamId, overrideMember, form);
      const overrideApiUrl = `${BASE_URL}${API_ENDPOINTS.team.memberOverride}`;

      logOverrideDebug("OVERRIDE MEMBER ID:", {
        teamId: payload.teamId,
        teamMemberId: payload.teamMemberId,
        employeeId: payload.employeeId,
        userId: overrideMember.userId ?? overrideMember.employee?.userId ?? ""
      });
      logOverrideDebug("OVERRIDE API URL:", overrideApiUrl);
      logOverrideDebug("OVERRIDE API METHOD:", "PUT");
      logOverrideDebug("OVERRIDE PAYLOAD:", payload);
      logOverrideDebug("SENT CUSTOM DAYS:", payload.reportingDays ?? []);
      logOverrideDebug("SENT FLAG:", payload.customReportingDays);
      logOverrideDebug(
        "SENT PROJECT OVERRIDE:",
        payload.differentProject
          ? {
            projectId: payload.projectId
          }
          : null
      );

      const saveResponse = await updateTeamMemberOverride(payload);
      logOverrideDebug("OVERRIDE API RESPONSE:", saveResponse?.data ?? saveResponse);
      notifyTeamDataChanged({ teamId: team.teamId, reason: "member-override-updated" });

      const refreshedTeam = await refreshTeam();
      logOverrideDebug("OVERRIDE REFETCH RESPONSE:", refreshedTeam?.raw ?? refreshedTeam);
      const refreshedMember = findMatchingTeamMember(
        refreshedTeam?.members || [],
        overrideMember
      );

      if (!refreshedMember) {
        throw new Error(
          "The override was saved, but the refreshed team data did not include the selected member."
        );
      }

      const mismatches = [];
      if (
        form.customShift &&
        toNumberId(refreshedMember.shiftId ?? refreshedMember.shift?.shiftId) !==
        toNumberId(form.overrideShiftId)
      ) {
        mismatches.push("custom shift");
      }
      const selectedProjectId = toNumberId(form.projectId);
      const selectedReportingDays = normalizeReportingDays(form.reportingDays);
      const selectedWeeklyOffDays = normalizeWeeklyOffDays(form.weeklyOffDays);
      const returnedProjectId = toNumberId(
        refreshedMember.overrideProjectId ?? refreshedMember.projectId
      );
      const returnedReportingDays = normalizeReportingDays(
        refreshedMember.overrideReportingDays?.length > 0
          ? refreshedMember.overrideReportingDays
          : refreshedMember.wfoDays
      );
      const returnedCustomDaysFlag = refreshedMember.customReportingDays === true;
      const returnedCustomWeeklyOffDaysFlag =
        refreshedMember.customWeeklyOffDays === true;
      const returnedWeeklyOffDays = normalizeWeeklyOffDays(
        refreshedMember.overrideWeeklyOffDays
      );

      if (form.differentProject) {
        if (selectedProjectId == null) {
          mismatches.push("selected project");
        } else if (returnedProjectId !== selectedProjectId) {
          mismatches.push("selected project");
        }

        if (
          refreshedMember.differentProject !== true &&
          refreshedMember.isCrossMapped !== true
        ) {
          mismatches.push("cross-team flag");
        }
      }

      if (form.customReportingDays) {
        if (returnedCustomDaysFlag !== true) {
          mismatches.push("custom reporting days flag");
        }

        if (!areDayListsEqual(returnedReportingDays, selectedReportingDays)) {
          mismatches.push("custom reporting days");
        }
      }

      if (returnedCustomWeeklyOffDaysFlag !== Boolean(form.customWeeklyOffDays)) {
        mismatches.push("custom weekly off days flag");
      }

      if (
        form.customWeeklyOffDays &&
        JSON.stringify(returnedWeeklyOffDays) !== JSON.stringify(selectedWeeklyOffDays)
      ) {
        mismatches.push("custom weekly off days");
      }

      logOverrideDebug("RETURNED CUSTOM DAYS:", returnedReportingDays);
      logOverrideDebug("RETURNED FLAG:", returnedCustomDaysFlag);
      logOverrideDebug("RETURNED CUSTOM WEEKLY OFF DAYS:", returnedWeeklyOffDays);
      logOverrideDebug("RETURNED CUSTOM WEEKLY OFF FLAG:", returnedCustomWeeklyOffDaysFlag);
      logOverrideDebug("OVERRIDE COMPARISON:", {
        sentProjectId: selectedProjectId,
        returnedProjectId,
        sentCustomDays: selectedReportingDays,
        returnedCustomDays: returnedReportingDays,
        sentCustomWeeklyOffDays: selectedWeeklyOffDays,
        returnedCustomWeeklyOffDays: returnedWeeklyOffDays,
        sentFlag: Boolean(form.customReportingDays),
        returnedFlag: returnedCustomDaysFlag,
        sentCustomWeeklyOffFlag: Boolean(form.customWeeklyOffDays),
        returnedCustomWeeklyOffFlag: returnedCustomWeeklyOffDaysFlag,
        sentEmployeeId: payload.employeeId,
        returnedEmployeeId: refreshedMember.employeeId,
        returnedUserId: refreshedMember.userId
      });

      if (mismatches.length > 0) {
        throw new Error(
          `The override was not persisted for ${mismatches.join(" and ")}.`
        );
      }

      toastSuccess("Member override saved");
      return refreshedMember;
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to save member override"));
      throw error;
    } finally {
      setIsSavingOverride(false);
    }
  };

  const handleSaveTeam = async (form) => {
    if (!team) {
      return;
    }

    setIsSavingTeam(true);

    try {
      const selectedWeeklyOffDays = Array.isArray(form.weeklyOffDays)
        ? [...form.weeklyOffDays]
        : [];
      await updateTeam(
        buildUpdateTeamPayload({
          teamId: team.teamId,
          teamNumber: form.teamNumber,
          teamName: form.teamName,
          projectId: form.projectId ?? team.projectId,
          reportingManagerId: form.reportingManagerId ?? team.reportingManagerId,
          engagementType: form.engagementType ?? team.engagementType,
          reportingDays: form.reportingDays ?? team.reportingDays,
          shiftId: team.shiftId,
          employeeIds:
            form.employeeIds ??
            (team.members || [])
              .map((member) => member.employeeId)
              .filter(Boolean)
        })
      );

      try {
        await updateTeamWeeklyOff({
          teamId: Number(team.teamId),
          weeklyOffDays: selectedWeeklyOffDays
        });
      } catch (error) {
        toastError(
          `Team details were updated, but weekly off days were not saved: ${
            extractApiErrorMessage(error, "Please retry saving the weekly off days.")
          }`
        );
        return;
      }

      let refreshedWeeklyOffDays = selectedWeeklyOffDays;
      try {
        const response = await getTeams({ cacheTTL: 0, dedupe: false });
        const refreshedTeam = normalizeCollection(response.data)
          .map((item) => normalizeTeamRecord(item))
          .find((item) => String(item?.teamId ?? "") === String(team.teamId));
        if (refreshedTeam) {
          refreshedWeeklyOffDays = refreshedTeam.weeklyOffDays ?? selectedWeeklyOffDays;
        } else {
          toastError("Team changes were saved, but the refreshed team list did not include this team.");
        }
      } catch (error) {
        toastError(
          `Team changes were saved, but the team list could not be refreshed: ${
            extractApiErrorMessage(error, "Unable to reload teams.")
          }`
        );
      }

      notifyTeamDataChanged({
        teamId: team.teamId,
        reason: "team-updated",
        weeklyOffDays: refreshedWeeklyOffDays
      });
      toastSuccess("Team and weekly off days updated successfully");
      setIsEditTeamOpen(false);
      try {
        await refreshTeam();
      } catch (error) {
        toastError(
          `Team changes were saved, but the details could not be refreshed: ${
            extractApiErrorMessage(error, "Unable to reload team details.")
          }`
        );
      }
      setTeam((current) =>
        current ? { ...current, weeklyOffDays: refreshedWeeklyOffDays } : current
      );
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to update team"));
    } finally {
      setIsSavingTeam(false);
    }
  };

  const handleDeleteConfirm = async () => {
    if (!team) {
      return;
    }

    setIsDeletingTeam(true);

    try {
      await deleteTeam(team.teamId);
      toastSuccess("Team deleted");
      navigate("/teams");
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to delete team"));
    } finally {
      setIsDeletingTeam(false);
    }
  };

  const handleAddMembers = async (employeeIds = []) => {
    if (!team?.teamId || employeeIds.length === 0) {
      toastError("Select an employee to add");
      return;
    }

    setIsAddingMembers(true);
    try {
      await addTeamMembers(buildAddMembersPayload(team.teamId, employeeIds));
      notifyTeamDataChanged({ teamId: team.teamId, reason: "members-added" });
      const employeeLabel = employeeIds.length === 1 ? employeeIds[0] : `${employeeIds.length} employees`;
      toastSuccess(`${employeeLabel} added to ${team.teamName || "the"} team`);
      setIsAddMembersOpen(false);
      await refreshTeam();
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to add team member"));
    } finally {
      setIsAddingMembers(false);
    }
  };

  const handleConfirmRemoveMember = async () => {
    if (!team || !removeMember) {
      return;
    }

    setIsRemovingMember(true);

    try {
      await removeTeamMember(team.teamId, removeMember.employeeId);
      notifyTeamDataChanged({ teamId: team.teamId, reason: "member-removed" });
      toastSuccess("Member removed");
      setRemoveMember(null);
      await refreshTeam().catch(() => { });
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to remove member"));
    } finally {
      setIsRemovingMember(false);
    }
  };

  const backButtonLabel = isMyTeamMode ? "Back to Dashboard" : "Back to Teams";
  const backButtonTarget = isMyTeamMode ? "/dashboard" : "/teams";
  const handleBack = () => {
    if (!isMyTeamMode && location.state?.fromTeamsListing === true) {
      navigate(-1);
      return;
    }
    navigate(backButtonTarget);
  };

  if (isLoading) {
    return (
      <div className="teams-page">
        <div className="teams-details-back-row">
          <div className="teams-skeleton-back-button" />
        </div>

        <div className="teams-details-grid">
          <CardSkeleton count={2} variant="panel" />
          <CardSkeleton count={1} variant="panel" />
        </div>

        <CardSkeleton count={1} variant="panel" />
        <TableSkeleton
          rows={4}
          columns={[
            { width: "minmax(220px, 1.5fr)", headerWidth: "72%" },
            { width: "120px", headerWidth: "64%" },
            { width: "minmax(220px, 1.35fr)", headerWidth: "72%" },
            { width: "160px", type: "stacked", headerWidth: "64%" },
            { width: "160px", type: "stacked", headerWidth: "64%" },
            { width: "140px", type: "actions", headerWidth: "54%" }
          ]}
        />
      </div>
    );
  }

  if (!team) {
    return (
      <div className="teams-page">
        <button
          type="button"
          className="teams-back-btn"
          onClick={handleBack}
        >
          <FaArrowLeft />
          {backButtonLabel}
        </button>

        <EmptyState
          className="teams-empty-state teams-detail-empty"
          message={
            isMyTeamMode
              ? "You are not assigned to a team yet."
              : "Team not found."
          }
        />
      </div>
    );
  }

  return (
    <div className="teams-page">
      <button
        type="button"
        className="teams-back-btn"
        onClick={handleBack}
      >
        <FaArrowLeft />
        {backButtonLabel}
      </button>

      <div className={`teams-details-grid ${!isMyTeamMode ? "teams-details-grid--admin" : ""}`}>
        <section className="teams-summary-card">
          <div className="teams-summary-header">
            <div>
              <span className="teams-section-kicker">Team Summary</span>

              <h2>{team.teamName || "Team"}</h2>

              <p>Members, project alignment and reporting setup.</p>
            </div>

            {canEditTeam && (
              <div className="team-summary-actions">
                <button
                  type="button"
                  className="team-action-btn secondary"
                  onClick={handleEditTeam}
                >
                  Edit Team
                </button>

                {canDeleteTeam && (
                  <button
                    type="button"
                    className="team-action-btn danger"
                    onClick={handleDeleteTeam}
                  >
                    Delete Team
                  </button>
                )}
              </div>
            )}
          </div>

          <div className="teams-summary-list">
            <div className="teams-summary-row">
              <span className="teams-summary-label">Team ID</span>
              <strong className="teams-summary-value">
                {team.teamId ?? team.id ?? "-"}
              </strong>
            </div>

            <div className="teams-summary-row">
              <span className="teams-summary-label">Team Number</span>
              <strong className="teams-summary-value">{team.teamNumber || "-"}</strong>
            </div>

            <div className="teams-summary-row">
              <span className="teams-summary-label">Reporting Manager</span>
              <strong className="teams-summary-value">
                {team.reportingManagerName || team.reportingManager || "-"}
              </strong>
            </div>

            <div className="teams-summary-row">
              <span className="teams-summary-label">Project Name</span>
              <strong className="teams-summary-value">{team.projectName || "-"}</strong>
            </div>

            <div className="teams-summary-row">
              <span className="teams-summary-label">Engagement Type</span>
              <strong className="teams-summary-value">
                {team.engagementType || "-"}
              </strong>
            </div>

            <div className="teams-summary-row">
              <span className="teams-summary-label">Total Members</span>
              <strong className="teams-summary-value">
                {summary?.totalMembers || 0}
              </strong>
            </div>
          </div>
        </section>

        {isMyTeamMode ? (
          <>
            <TeamRequestPanels
              currentEmployeeId={currentEmployeeCode}
              refreshKey={requestRefreshKey}
              members={team?.members ?? []}
              onRequestUpdated={() => {
                notifyTeamDataChanged({ teamId: team?.teamId, reason: "team-request-updated" });
                return refreshTeam().catch(() => { });
              }}
              onRequestViewChange={setActiveRequestView}
              activeRequestView={activeRequestView}
            />

          </>
        ) : <TeamChangeRequestPanel
          team={team}
          approverId={currentEmployeeId}
          canManage={canManageShiftRequests}
          onRequestUpdated={() => {
            notifyTeamDataChanged({ teamId: team?.teamId, reason: "team-request-updated" });
            return refreshTeam().catch(() => { });
          }}
        />}
      </div>

      {!isMyTeamMode && <TeamReportingDays
        teamName={team.teamName}
        days={selectedWeekReportingDays}
        weeklyOffDays={team.weeklyOffDays ?? []}
        draftDays={draftReportingDays}
        isEditing={isEditingReportingDays}
        saving={isSavingReportingDays}
        loadingSchedule={isLoadingReportingSchedule}
        scheduleError={reportingScheduleError}
        timelineOptions={reportingTimelineOptions}
        selectedTimeline={selectedReportingTimeline}
        canManage={canEditTeam}
        onEdit={handleOpenReportingDays}
        onCancel={handleCancelReportingDays}
        onSave={handleSaveReportingDays}
        onToggleDay={handleToggleReportingDay}
        onTimelineChange={loadReportingSchedule}
        onRetrySchedule={() => loadReportingSchedule(selectedReportingTimeline)}
        shift={team.shift}
        onAssignShift={handleOpenAssignShift}
        onAssignWeekends={() => setIsAssignWeekendsOpen(true)}
        onCreateShift={() => setIsCreateShiftOpen(true)}
        canCreateShift={canCreateShift}
      />}

      <TeamMembersTable
        members={team.members || []}
        teamData={team}
        selectedWeekReportingDates={selectedWeekReportingDates}
        selectedWeek={selectedRosterWeek}
        weekLoading={isLoadingRosterWeek}
        weekError={rosterWeekError}
        onWeekChange={loadRosterWeek}
        reportingDays={team.reportingDays || TEAM_DAY_OPTIONS}
        isAdmin={canManageTeamMembers}
        canAddMember={canManageTeamMembers}
        onAddMember={() => setIsAddMembersOpen(true)}
        selfServiceShiftActions={isMyTeamMode}
        currentEmployeeMember={currentEmployeeMember}
        authenticatedEmployeeId={currentEmployeeCode}
        authenticatedIds={[currentEmployeeId, currentEmployeeCode, currentUserId]}
        onOverride={handleOpenOverride}
        onRemove={handleRemoveMember}
        availableShifts={availableShifts}
        loadingShifts={isLoadingShifts}
        onLoadShifts={handleLoadMemberShifts}
        onAssignMemberShift={handleAssignMemberShift}
        onUnassignMemberShift={handleUnassignMemberShift}
        onRequestChange={handleOpenShiftChange}
        onSwapShift={handleOpenShiftSwap}
      />

      {shiftChangeMember && (
        <ShiftChangeModal
          member={shiftChangeMember}
          requester={currentEmployeeMember}
          members={team?.members ?? []}
          shifts={availableShifts}
          selfServiceMode={isMyTeamMode}
          saving={isSavingShiftRequest}
          onClose={() => setShiftChangeMember(null)}
          onSubmit={handleSubmitShiftChange}
        />
      )}

      {shiftSwapMember && (
        <ShiftSwapModal
          member={shiftSwapMember}
          requester={currentEmployeeMember}
          members={shiftSwapMembers.length ? shiftSwapMembers : team?.members ?? []}
          shifts={availableShifts}
          teamId={team?.teamId ?? team?.id}
          saving={isSavingShiftRequest}
          loadingShifts={isLoadingShifts}
          loadingEmployeeInfo={isLoadingEmployeeProfile}
          loadingTeamMembers={isLoadingSwapMembers}
          employeeInfoError={employeeProfileLoadError}
          onClose={() => setShiftSwapMember(null)}
          onSubmit={handleSubmitShiftSwap}
        />
      )}

      {isAssignShiftOpen && (
        <AssignTeamShiftModal
          open
          shifts={availableShifts}
          assignedShiftId={team.shiftId}
          loading={isLoadingShifts}
          saving={isSavingShift}
          canDeleteShift={canDeleteShift}
          deletingShiftId={deletingShiftId}
          onClose={() => setIsAssignShiftOpen(false)}
          onSave={handleAssignShift}
          onDeleteShift={handleDeleteShift}
        />
      )}

      <AssignWeekendsModal
        open={isAssignWeekendsOpen}
        initialTeamId={team?.teamId ?? ""}
        fixedTeamId={team?.teamId ?? ""}
        onClose={() => setIsAssignWeekendsOpen(false)}
        onSaved={(savedTeam) => {
          setTeam((current) =>
            current && String(current.teamId) === String(savedTeam?.teamId)
              ? { ...current, weeklyOffDays: savedTeam.weeklyOffDays ?? [] }
              : current
          );
        }}
      />

      {isCreateShiftOpen && <CreateShiftModal
        open={isCreateShiftOpen}
        saving={isSavingShift}
        onClose={() => {
          if (!createShiftRequestInFlight.current) setIsCreateShiftOpen(false);
        }}
        onCreate={handleCreateShift}
      />}

      <AddMembersModal
        open={isAddMembersOpen}
        team={team}
        onClose={() => setIsAddMembersOpen(false)}
        onSave={handleAddMembers}
        saving={isAddingMembers}
        singleSelect
      />

      <OverrideMemberModal
        open={isOverrideOpen}
        member={overrideMember}
        shifts={availableShifts}
        loadingShifts={isLoadingShifts}
        teamProjectName={team.projectName}
        onClose={() => {
          setIsOverrideOpen(false);
          setOverrideMember(null);
        }}
        onSave={handleSaveOverride}
        saving={isSavingOverride}
      />

      <EditTeamModal
        key={`${isEditTeamOpen ? "open" : "closed"}-${team?.teamId ?? ""}`}
        open={isEditTeamOpen}
        team={team}
        onClose={() => setIsEditTeamOpen(false)}
        onSave={handleSaveTeam}
        saving={isSavingTeam}
      />

      <DeleteTeamModal
        open={isDeleteTeamOpen}
        team={team}
        onClose={() => setIsDeleteTeamOpen(false)}
        onDelete={handleDeleteConfirm}
        saving={isDeletingTeam}
      />

      <RemoveMemberModal
        open={!!removeMember}
        member={removeMember}
        onClose={() => setRemoveMember(null)}
        onRemove={handleConfirmRemoveMember}
        saving={isRemovingMember}
      />
    </div>
  );
}

export default TeamDetails;
