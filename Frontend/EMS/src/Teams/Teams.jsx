// import React, { useCallback, useEffect, useMemo, useState } from "react";
// import { FaPlus, FaSearch, FaUsers } from "react-icons/fa";
// import { useNavigate } from "react-router-dom";
// import { toastError, toastSuccess } from "@/components/common/toast/toastService";
// import "./Teams.css";
// import AppPagination from "../components/AppPagination";
// import EmptyState from "../components/EmptyState";
// import { CardSkeleton } from "../components/Skeletons";
// import AddTeamModal from "./AddTeamModal";
// import TeamCard from "./TeamCard";
// import { BASE_URL } from "../api/config";
// import { API_ENDPOINTS } from "../api/endpoints";
// import { createTeam, getTeamById, getTeams } from "../services/teamService";
// import { hasAddPermission } from "../utils/authorization";
// import {
//   buildCreateTeamPayload,
//   extractApiErrorMessage,
//   normalizeCollection,
//   normalizeTeamRecord
// } from "./teamUtils";

// const PAGE_SIZE = 6;

// const logCreateTeamDebug = (...args) => {
//   if (import.meta.env.DEV) {
//     console.log(...args);
//   }
// };

// const logTeamMemberCountDebug = (...args) => {
//   if (import.meta.env.DEV) {
//     console.log(...args);
//   }
// };

// const getTeamIdValue = (team = {}) =>
//   String(team?.teamId ?? team?.id ?? "").trim();

// const normalizeMemberCount = (team = {}) =>
//   Number(team?.memberCount || team?.membersCount || team?.members?.length || 0) || 0;

// const enrichTeamMemberCount = async (team, signal) => {
//   const teamId = getTeamIdValue(team);
//   const fallbackMemberCount = normalizeMemberCount(team);

//   logTeamMemberCountDebug("teamId:", teamId);

//   if (!teamId) {
//     logTeamMemberCountDebug("/api/Team/{teamId} response:", null);
//     logTeamMemberCountDebug("extracted member count:", fallbackMemberCount);
//     logTeamMemberCountDebug("final member count displayed:", fallbackMemberCount);

//     return {
//       ...team,
//       memberCount: fallbackMemberCount,
//       membersCount: fallbackMemberCount
//     };
//   }

//   try {
//     const response = await getTeamById(teamId, {
//       signal,
//       cacheTTL: 60 * 1000
//     });

//     logTeamMemberCountDebug("/api/Team/{teamId} response:", response.data);

//     const detailedTeam = normalizeTeamRecord(response.data);
//     const extractedMemberCount = normalizeMemberCount(detailedTeam);
//     const finalMemberCount = extractedMemberCount || fallbackMemberCount;

//     logTeamMemberCountDebug("extracted member count:", extractedMemberCount);
//     logTeamMemberCountDebug("final member count displayed:", finalMemberCount);

//     return {
//       ...team,
//       ...detailedTeam,
//       members: detailedTeam?.members ?? team.members ?? [],
//       memberCount: finalMemberCount,
//       membersCount: finalMemberCount,
//       raw: detailedTeam?.raw ?? team.raw ?? response.data
//     };
//   } catch (error) {
//     if (error?.code === "ERR_CANCELED") {
//       throw error;
//     }

//     logTeamMemberCountDebug("/api/Team/{teamId} response:", error?.response?.data ?? error);
//     logTeamMemberCountDebug("extracted member count:", fallbackMemberCount);
//     logTeamMemberCountDebug("final member count displayed:", fallbackMemberCount);

//     return {
//       ...team,
//       memberCount: fallbackMemberCount,
//       membersCount: fallbackMemberCount
//     };
//   }
// };

// const getNextTeamNumber = (teams = []) => {
//   const highestNumber = teams.reduce((max, team) => {
//     const match = String(team.teamNumber || "").match(/(\d+)/);

//     if (!match) {
//       return max;
//     }

//     return Math.max(max, Number.parseInt(match[1], 10) || max);
//   }, 0);

//   return `TM-${String(highestNumber + 1 || 1).padStart(2, "0")}`;
// };

// function Teams() {
//   const navigate = useNavigate();
//   const [teams, setTeams] = useState([]);
//   const [searchTerm, setSearchTerm] = useState("");
//   const [currentPage, setCurrentPage] = useState(1);
//   const [isLoading, setIsLoading] = useState(true);
//   const [isAddTeamOpen, setIsAddTeamOpen] = useState(false);
//   const [isSavingTeam, setIsSavingTeam] = useState(false);
//   const canAddTeam = hasAddPermission("Teams");

//   const fetchTeams = useCallback(async (signal) => {
//     setIsLoading(true);

//     try {
//       const res = await getTeams({
//         signal,
//         cacheTTL: 60 * 1000
//       });

//       const normalizedTeams = normalizeCollection(res.data)
//         .map((team) => normalizeTeamRecord(team))
//         .filter(Boolean);

//       const enrichedTeams = await Promise.all(
//         normalizedTeams.map((team) => enrichTeamMemberCount(team, signal))
//       );

//       setTeams(enrichedTeams);
//       return enrichedTeams;
//     } catch (error) {
//       if (error?.code === "ERR_CANCELED") {
//         return [];
//       }

//       setTeams([]);
//       toastError(extractApiErrorMessage(error, "Failed to load teams"));
//       return [];
//     } finally {
//       setIsLoading(false);
//     }
//   }, []);

//   useEffect(() => {
//     const controller = new AbortController();
//     void fetchTeams(controller.signal);

//     return () => controller.abort();
//   }, [fetchTeams]);

//   useEffect(() => {
//     setCurrentPage(1);
//   }, [searchTerm]);

//   const filteredTeams = useMemo(() => {
//     const query = searchTerm.trim().toLowerCase();

//     if (!query) {
//       return teams;
//     }

//     return teams.filter((team) => {
//       const memberNames = (team.members || []).map((member) =>
//         String(member.employeeName || member.name || "").toLowerCase()
//       );

//       return [
//         team.teamNumber,
//         team.teamName,
//         team.reportingManagerName,
//         team.reportingManager,
//         team.projectName,
//         team.engagementType,
//         ...(team.reportingDays || []),
//         ...memberNames
//       ]
//         .filter(Boolean)
//         .some((value) => String(value).toLowerCase().includes(query));
//     });
//   }, [searchTerm, teams]);

//   const totalPages = Math.max(1, Math.ceil(filteredTeams.length / PAGE_SIZE));
//   const safeCurrentPage = Math.min(currentPage, totalPages);

//   useEffect(() => {
//     if (safeCurrentPage !== currentPage) {
//       setCurrentPage(safeCurrentPage);
//     }
//   }, [currentPage, safeCurrentPage]);

//   const paginatedTeams = useMemo(() => {
//     const startIndex = (safeCurrentPage - 1) * PAGE_SIZE;
//     return filteredTeams.slice(startIndex, startIndex + PAGE_SIZE);
//   }, [filteredTeams, safeCurrentPage]);

//   const nextTeamNumber = useMemo(() => getNextTeamNumber(teams), [teams]);

//   const handleCreateTeam = async (payload) => {
//     const requestPayload = buildCreateTeamPayload(payload);
//     const createTeamApiUrl = `${BASE_URL}${API_ENDPOINTS.team.create}`;

//     logCreateTeamDebug("CREATE TEAM PAYLOAD:", requestPayload);
//     logCreateTeamDebug("TEAM NUMBER:", requestPayload.teamNumber);
//     logCreateTeamDebug("TEAM NAME:", requestPayload.teamName);
//     logCreateTeamDebug(
//       "REPORTING MANAGER:",
//       payload?.reportingManagerName || requestPayload.reportingManagerId
//     );
//     logCreateTeamDebug("REPORTING MANAGER ID:", requestPayload.reportingManagerId);
//     logCreateTeamDebug("ENGAGEMENT TYPE:", requestPayload.engagementType);
//     logCreateTeamDebug("PROJECT ID:", requestPayload.projectId);
//     logCreateTeamDebug("DEFAULT REPORTING DAYS:", requestPayload.reportingDays);
//     logCreateTeamDebug("TEAM MEMBERS:", requestPayload.employeeIds);
//     logCreateTeamDebug("CREATE TEAM API URL:", createTeamApiUrl);
//     logCreateTeamDebug("CREATE TEAM API METHOD:", "POST");

//     setIsSavingTeam(true);

//     try {
//       const response = await createTeam(requestPayload);

//       logCreateTeamDebug("CREATE TEAM API RESPONSE:", response?.data ?? response);

//       toastSuccess("Team created successfully");
//       await fetchTeams().catch(() => {});

//       return response.data;
//     } catch (error) {
//       logCreateTeamDebug("CREATE TEAM API ERROR:", error?.response?.data ?? error);
//       toastError(extractApiErrorMessage(error, "Unable to create team"));
//       return null;
//     } finally {
//       setIsSavingTeam(false);
//     }
//   };

//   if (isLoading) {
//     return (
//       <div className="teams-page">
//         <div className="teams-header">
//           <div className="teams-header-copy">
//             <div className="teams-skeleton-title" />
//             <div className="teams-skeleton-subtitle" />
//           </div>

//           <div className="teams-header-actions">
//             <div className="teams-skeleton-badge" />
//             <div className="teams-skeleton-button" />
//           </div>
//         </div>

//         <div className="teams-toolbar">
//           <div className="teams-skeleton-search" />
//           <div className="teams-skeleton-note" />
//         </div>

//         <CardSkeleton count={3} variant="panel" />
//       </div>
//     );
//   }

//   return (
//     <div className="teams-page">
//       <div className="teams-header">
//         <div className="teams-header-copy">
//           <h2 className="teams-title">Teams</h2>
//           <p className="teams-subtitle">
//             Click a team to view members, project details and reporting days.
//           </p>
//         </div>

//         <div className="teams-header-actions">
//           <span className="teams-count-badge">
//             <FaUsers />
//             {teams.length} {teams.length === 1 ? "Team" : "Teams"}
//           </span>

//           {canAddTeam && (
//             <button
//               type="button"
//               className="teams-add-btn"
//               onClick={() => setIsAddTeamOpen(true)}
//             >
//               <FaPlus />
//               Add Team
//             </button>
//           )}
//         </div>
//       </div>

//       <div className="teams-toolbar">
//         <label className="teams-search-wrap" htmlFor="teams-search">
//           <FaSearch className="teams-search-icon" aria-hidden="true" />

//           <input
//             id="teams-search"
//             className="teams-search-input"
//             type="search"
//             value={searchTerm}
//             onChange={(event) => setSearchTerm(event.target.value)}
//             placeholder="Search teams, manager, project or members"
//           />
//         </label>

//       </div>

//       {filteredTeams.length === 0 ? (
//         <EmptyState
//           className="teams-empty-state"
//           message={
//             searchTerm.trim() ? "No teams match your search." : "No teams available."
//           }
//         />
//       ) : (
//         <>
//           <div className="teams-grid">
//             {paginatedTeams.map((team) => (
//               <TeamCard
//                 key={team.teamId || team.id}
//                 team={team}
//                 onClick={() => {
//                   const teamRouteId = team.teamId ?? team.id;
//                   if (!teamRouteId) {
//                     return;
//                   }

//                   navigate(`/teams/${teamRouteId}`, {
//                     state: { team }
//                   });
//                 }}
//               />
//             ))}
//           </div>

//           <AppPagination
//             totalItems={filteredTeams.length}
//             currentPage={safeCurrentPage}
//             pageSize={PAGE_SIZE}
//             onPageChange={setCurrentPage}
//             itemLabel="teams"
//           />
//         </>
//       )}

//       <AddTeamModal
//         open={isAddTeamOpen}
//         defaultTeamNumber={nextTeamNumber}
//         onClose={() => setIsAddTeamOpen(false)}
//         onCreate={handleCreateTeam}
//         onOpenExistingTeam={(teamId) => {
//           setIsAddTeamOpen(false);
//           if (teamId) {
//             navigate(`/teams/${teamId}`);
//           }
//         }}
//         saving={isSavingTeam}
//       />
//     </div>
//   );
// }

// export default Teams;




import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { FaCalendarAlt, FaChevronDown, FaFileExcel, FaPlus, FaSearch, FaUsers } from "react-icons/fa";
import { useLocation, useNavigate } from "react-router-dom";
import { toastError, toastSuccess } from "@/components/common/Toast/toastService";
import "./Teams.css";
import AppPagination from "../components/AppPagination";
import EmptyState from "../components/EmptyState";
import { CardSkeleton } from "../components/Skeletons";
import AddTeamModal from "./AddTeamModal";
import AssignWeekendsModal from "./AssignWeekendsModal";
import TeamCard from "./TeamCard";
import { BASE_URL } from "../api/config";
import { API_ENDPOINTS } from "../api/endpoints";
import {
  createTeam,
  downloadReportingDaysTemplate,
  downloadTeamReportingDaysTemplate,
  exportTeams,
  getTeamById,
  getTeams,
  uploadReportingDays,
  uploadTeamReportingDays,
  updateTeamReportingDays,
  updateTeamWeeklyOff
} from "../services/teamService";
import {
  extractDownloadFileName,
  getDownloadContentType,
  getDownloadErrorMessage
} from "../utils/downloadUtils";
import { hasAddPermission, hasEditPermission } from "../utils/authorization";
import { notifyTeamDataChanged, subscribeToTeamDataChanges } from "./teamDataSync";
import {
  buildCreateTeamPayload,
  buildUpdateReportingDaysPayload,
  extractApiErrorMessage,
  normalizeCollection,
  normalizeReportingDaysForUi,
  normalizeTeamRecord
} from "./teamUtils";

const PAGE_SIZE = 6;
const TEAMS_EXPORT_FALLBACK_FILE_NAME = "Teams_Export.xlsx";
const TEAMS_EXPORT_MIME_TYPE =
  "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
const dateInputToIsoDateTime = (value) => value ? `${value}T00:00:00.000Z` : "";
const getUploadedReportingDays = (record = {}) => normalizeReportingDaysForUi(
  record.reportingDays ?? record.ReportingDays ?? record.wfoDays ?? record.WfoDays ?? []
);
const reportingDaysSignature = (days = []) => [...days].sort().join("|");

const saveReportingDaysTemplate = async (response, fallbackFileName) => {
  const contentType = getDownloadContentType(response?.headers);

  if (/json|text\/html|text\/plain/i.test(String(contentType || ""))) {
    throw new Error(await getDownloadErrorMessage(
      { response },
      "The server returned an invalid template response."
    ));
  }

  const blob = response?.data instanceof Blob
    ? response.data
    : new Blob([response?.data], { type: contentType });
  if (!blob.size) {
    throw new Error("The downloaded template was empty.");
  }

  const fileName = extractDownloadFileName(
    response.headers,
    fallbackFileName,
    contentType
  );
  const downloadUrl = window.URL.createObjectURL(blob);
  const downloadLink = document.createElement("a");
  downloadLink.href = downloadUrl;
  downloadLink.download = fileName;
  downloadLink.rel = "noopener";
  document.body.appendChild(downloadLink);
  downloadLink.click();
  downloadLink.remove();
  window.setTimeout(() => window.URL.revokeObjectURL(downloadUrl), 1000);
};

const logCreateTeamDebug = (...args) => {
  if (import.meta.env.DEV) {
    console.log(...args);
  }
};

const logTeamMemberCountDebug = (...args) => {
  if (import.meta.env.DEV) {
    console.log(...args);
  }
};

const getTeamIdValue = (team = {}) =>
  String(team?.teamId ?? team?.id ?? "").trim();

const normalizeMemberCount = (team = {}) =>
  Number(team?.memberCount || team?.membersCount || team?.members?.length || 0) || 0;

const enrichTeamMemberCount = async (team, signal, cacheTTL = 60 * 1000) => {
  const teamId = getTeamIdValue(team);
  const fallbackMemberCount = normalizeMemberCount(team);

  logTeamMemberCountDebug("teamId:", teamId);

  if (!teamId) {
    logTeamMemberCountDebug("/api/Team/{teamId} response:", null);
    logTeamMemberCountDebug("extracted member count:", fallbackMemberCount);
    logTeamMemberCountDebug("final member count displayed:", fallbackMemberCount);

    return {
      ...team,
      memberCount: fallbackMemberCount,
      membersCount: fallbackMemberCount
    };
  }

  try {
    const response = await getTeamById(teamId, {
      signal,
      cacheTTL,
      dedupe: cacheTTL > 0,
    });

    logTeamMemberCountDebug("/api/Team/{teamId} response:", response.data);

    const detailedTeam = normalizeTeamRecord(response.data);
    const extractedMemberCount = normalizeMemberCount(detailedTeam);
    const finalMemberCount = extractedMemberCount || fallbackMemberCount;

    logTeamMemberCountDebug("extracted member count:", extractedMemberCount);
    logTeamMemberCountDebug("final member count displayed:", finalMemberCount);

    return {
      ...team,
      ...detailedTeam,
      members: detailedTeam?.members ?? team.members ?? [],
      memberCount: finalMemberCount,
      membersCount: finalMemberCount,
      raw: detailedTeam?.raw ?? team.raw ?? response.data
    };
  } catch (error) {
    if (error?.code === "ERR_CANCELED") {
      throw error;
    }

    logTeamMemberCountDebug("/api/Team/{teamId} response:", error?.response?.data ?? error);
    logTeamMemberCountDebug("extracted member count:", fallbackMemberCount);
    logTeamMemberCountDebug("final member count displayed:", fallbackMemberCount);

    return {
      ...team,
      memberCount: fallbackMemberCount,
      membersCount: fallbackMemberCount
    };
  }
};

function Teams() {
  const navigate = useNavigate();
  const location = useLocation();
  const restoredListingState = location.state?.teamsListingState;
  const [teams, setTeams] = useState([]);
  const [searchTerm, setSearchTerm] = useState(() => String(restoredListingState?.searchTerm ?? ""));
  const [currentPage, setCurrentPage] = useState(() => {
    const page = Number(restoredListingState?.currentPage);
    return Number.isInteger(page) && page > 0 ? page : 1;
  });
  const [isLoading, setIsLoading] = useState(true);
  const [isAddTeamOpen, setIsAddTeamOpen] = useState(false);
  const [isSavingTeam, setIsSavingTeam] = useState(false);
  const [isExportingTeams, setIsExportingTeams] = useState(false);
  const [reportingDaysFile, setReportingDaysFile] = useState(null);
  const [reportingTemplateWeekStartDate, setReportingTemplateWeekStartDate] = useState("");
  const [reportingTemplateWeekEndDate, setReportingTemplateWeekEndDate] = useState("");
  const [reportingUploadSummary, setReportingUploadSummary] = useState(null);
  const [teamReportingDaysFile, setTeamReportingDaysFile] = useState(null);
  const [teamTemplateId, setTeamTemplateId] = useState("");
  const [teamTemplateWeekStartDate, setTeamTemplateWeekStartDate] = useState("");
  const [teamTemplateWeekEndDate, setTeamTemplateWeekEndDate] = useState("");
  const [teamReportingUploadSummary, setTeamReportingUploadSummary] = useState(null);
  const [isUploadingReportingDays, setIsUploadingReportingDays] = useState(false);
  const [isUploadingTeamReportingDays, setIsUploadingTeamReportingDays] = useState(false);
  const [isDownloadingReportingDaysTemplate, setIsDownloadingReportingDaysTemplate] = useState(false);
  const [isDownloadingTeamReportingDaysTemplate, setIsDownloadingTeamReportingDaysTemplate] = useState(false);
  const reportingDaysFileInputRef = useRef(null);
  const teamReportingDaysFileInputRef = useRef(null);
  const uploadsMenuRef = useRef(null);
  const [isAssignWeekendsOpen, setIsAssignWeekendsOpen] = useState(false);
  const [isUploadsMenuOpen, setIsUploadsMenuOpen] = useState(false);
  const [activeReportingUpload, setActiveReportingUpload] = useState(null);
  const canAddTeam = hasAddPermission("Teams");
  const previousSearchTerm = useRef(searchTerm);
  const canEditTeams = hasEditPermission("Teams");
  const isReportingUploadInProgress = isUploadingReportingDays || isUploadingTeamReportingDays;
  const numericTeamTemplateId = Number(teamTemplateId);
  const isAllTeamsReportingUploadValid =
    Boolean(reportingDaysFile) &&
    reportingDaysFile.name.toLowerCase().endsWith(".xlsx") &&
    Boolean(reportingTemplateWeekStartDate) &&
    Boolean(reportingTemplateWeekEndDate) &&
    reportingTemplateWeekEndDate >= reportingTemplateWeekStartDate;
  const isTeamWiseReportingUploadValid =
    Number.isInteger(numericTeamTemplateId) &&
    numericTeamTemplateId > 0 &&
    Boolean(teamTemplateWeekStartDate) &&
    Boolean(teamTemplateWeekEndDate) &&
    teamTemplateWeekEndDate >= teamTemplateWeekStartDate &&
    Boolean(teamReportingDaysFile) &&
    teamReportingDaysFile.name.toLowerCase().endsWith(".xlsx");
  const uploadSuccessfulRecords =
    reportingUploadSummary?.successfulRecords || reportingUploadSummary?.SuccessfulRecords || [];
  const uploadFailedRecords =
    reportingUploadSummary?.failedRecords || reportingUploadSummary?.FailedRecords || [];
  const uploadSuccessCount = Number(
    reportingUploadSummary?.successCount ?? reportingUploadSummary?.SuccessCount ?? 0
  );
  const uploadFailureCount = Number(
    reportingUploadSummary?.failureCount ?? reportingUploadSummary?.FailureCount ?? 0
  );
  const successfulTeamIds = [...new Set(uploadSuccessfulRecords
    .map((record) => record?.teamId ?? record?.TeamId)
    .filter((teamId) => teamId !== undefined && teamId !== null)
    .map(String))];
  const successfulTeamLabels = successfulTeamIds.map((teamId) => {
    const team = teams.find((item) => getTeamIdValue(item) === teamId);
    const teamLabel = team?.teamNumber || team?.teamName;
    return teamLabel ? `${teamLabel} (${teamId})` : `Team ${teamId}`;
  });
  const teamWiseUpdatedCount = Number(
    teamReportingUploadSummary?.updatedCount ?? teamReportingUploadSummary?.UpdatedCount ?? 0
  );
  const teamWiseFailureCount = Number(
    teamReportingUploadSummary?.failedCount ?? teamReportingUploadSummary?.FailedCount ?? 0
  );
  const teamWiseFailedEmployees =
    teamReportingUploadSummary?.failedEmployees || teamReportingUploadSummary?.FailedEmployees || [];
  const updateTeamDefaultReportingDays = async (teamId, days) => {
    const response = await updateTeamReportingDays(buildUpdateReportingDaysPayload(
      teamId,
      days,
      { weekStartDate: null, weekEndDate: null, isDefaultAllWeeks: true }
    ));
    if (response?.data?.success === false || response?.data?.data?.success === false) {
      throw new Error(response.data?.message || response.data?.data?.message || "The server did not confirm the team default update.");
    }
  };
  const syncBulkUploadDaysToTeamDefaults = async (records = []) => {
    if (records.length === 0) {
      return ["The upload response did not include row Reporting Days, so team defaults were left unchanged."];
    }
    const groupedRecords = new Map();
    records.forEach((record) => {
      const teamId = Number(record?.teamId ?? record?.TeamId);
      if (!Number.isInteger(teamId) || teamId <= 0) return;
      groupedRecords.set(teamId, [...(groupedRecords.get(teamId) || []), record]);
    });

    const warnings = [];
    for (const [teamId, teamRecords] of groupedRecords) {
      const daysByRecord = teamRecords.map(getUploadedReportingDays);
      const signatures = new Set(daysByRecord.map(reportingDaysSignature));
      if (daysByRecord.some((days) => days.length === 0) || signatures.size !== 1) {
        warnings.push(`Team ${teamId} has missing or different Reporting Days across uploaded rows, so its default was left unchanged.`);
        continue;
      }
      try {
        await updateTeamDefaultReportingDays(teamId, daysByRecord[0]);
      } catch (error) {
        warnings.push(`Rows for team ${teamId} uploaded, but its default days could not be updated: ${extractApiErrorMessage(error, "Team default update failed.")}`);
      }
    }
    if (records.length > 0 && groupedRecords.size === 0) {
      warnings.push("Uploaded rows did not include valid team IDs, so team defaults could not be updated.");
    }
    return warnings;
  };
  const syncTeamWiseUploadDaysToDefault = async (teamId, result) => {
    const successfulEmployees = result?.successfulEmployees || result?.SuccessfulEmployees || [];
    const employeeIds = new Set(successfulEmployees.map((employee) => String(
      typeof employee === "object"
        ? employee?.employeeId ?? employee?.EmployeeId ?? employee?.employeeCode ?? employee?.EmployeeCode ?? ""
        : employee
    ).trim().toLowerCase()).filter(Boolean));
    if (employeeIds.size === 0) {
      throw new Error("The upload response did not identify successful employees, so team default days could not be derived safely.");
    }

    const response = await getTeamById(teamId, {
      cacheTTL: 0,
      dedupe: false,
      params: { date: teamTemplateWeekStartDate }
    });
    const refreshedTeam = normalizeTeamRecord(response?.data);
    const matchedMembers = (refreshedTeam?.members || []).filter((member) => {
      const identifiers = [member.employeeId, member.employee_Id, member.employeeCode, member.id]
        .filter((value) => value !== undefined && value !== null)
        .map((value) => String(value).trim().toLowerCase());
      return identifiers.some((identifier) => employeeIds.has(identifier));
    });
    if (matchedMembers.length !== employeeIds.size) {
      throw new Error("The latest team GET did not return every successfully uploaded employee; team defaults were left unchanged.");
    }

    const daysByMember = matchedMembers.map(getUploadedReportingDays);
    const signatures = new Set(daysByMember.map(reportingDaysSignature));
    if (daysByMember.some((days) => days.length === 0) || signatures.size !== 1) {
      throw new Error("Uploaded employees have different or missing Reporting Days, so there is no single team default to apply.");
    }

    await updateTeamDefaultReportingDays(teamId, daysByMember[0]);
  };

  const closeReportingUploadPanel = () => {
    if (isReportingUploadInProgress) return;
    setActiveReportingUpload(null);
  };

  useEffect(() => {
    if (!isUploadsMenuOpen) return undefined;

    const closeMenuOnOutsideClick = (event) => {
      if (!uploadsMenuRef.current?.contains(event.target)) {
        setIsUploadsMenuOpen(false);
      }
    };

    document.addEventListener("mousedown", closeMenuOnOutsideClick);
    return () => document.removeEventListener("mousedown", closeMenuOnOutsideClick);
  }, [isUploadsMenuOpen]);

  const fetchTeams = useCallback(async (signal, { showLoading = true, cacheTTL = 60 * 1000 } = {}) => {
    if (showLoading) setIsLoading(true);

    try {
      const res = await getTeams({
        signal,
        cacheTTL,
        dedupe: cacheTTL > 0,
      });

      const normalizedTeams = normalizeCollection(res.data)
        .map((team) => normalizeTeamRecord(team))
        .filter(Boolean);

      const enrichedTeams = await Promise.all(
        normalizedTeams.map((team) => enrichTeamMemberCount(team, signal, cacheTTL))
      );

      setTeams(enrichedTeams);
      return enrichedTeams;
    } catch (error) {
      if (error?.code === "ERR_CANCELED") {
        return [];
      }

      if (showLoading) setTeams([]);
      toastError(extractApiErrorMessage(error, "Failed to load teams"));
      return [];
    } finally {
      if (showLoading) setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    void fetchTeams(controller.signal);

    return () => controller.abort();
  }, [fetchTeams]);

  useEffect(() => subscribeToTeamDataChanges(() => {
    void fetchTeams(undefined, { showLoading: false, cacheTTL: 0 });
  }), [fetchTeams]);

  useEffect(() => {
    if (previousSearchTerm.current !== searchTerm) {
      previousSearchTerm.current = searchTerm;
      setCurrentPage(1);
    }
  }, [searchTerm]);

  useEffect(() => {
    const teamsListingState = { searchTerm, currentPage, pageSize: PAGE_SIZE };
    const currentState = location.state?.teamsListingState;
    if (
      currentState?.searchTerm === teamsListingState.searchTerm &&
      currentState?.currentPage === teamsListingState.currentPage &&
      currentState?.pageSize === teamsListingState.pageSize
    ) return;

    navigate(`${location.pathname}${location.search}`, {
      replace: true,
      state: { ...(location.state ?? {}), teamsListingState }
    });
  }, [currentPage, location.pathname, location.search, location.state, navigate, searchTerm]);

  const filteredTeams = useMemo(() => {
    const query = searchTerm.trim().toLowerCase();

    if (!query) {
      return teams;
    }

    return teams.filter((team) => {
      const memberNames = (team.members || []).map((member) =>
        String(member.employeeName || member.name || "").toLowerCase()
      );

      return [
        team.teamNumber,
        team.teamName,
        team.reportingManagerName,
        team.reportingManager,
        team.projectName,
        team.engagementType,
        ...(team.reportingDays || []),
        ...memberNames
      ]
        .filter(Boolean)
        .some((value) => String(value).toLowerCase().includes(query));
    });
  }, [searchTerm, teams]);

  const totalPages = Math.max(1, Math.ceil(filteredTeams.length / PAGE_SIZE));
  const safeCurrentPage = Math.min(currentPage, totalPages);

  useEffect(() => {
    if (!isLoading && safeCurrentPage !== currentPage) {
      setCurrentPage(safeCurrentPage);
    }
  }, [currentPage, isLoading, safeCurrentPage]);

  const currentTeamsListingState = {
    searchTerm,
    currentPage: safeCurrentPage,
    pageSize: PAGE_SIZE
  };

  const paginatedTeams = useMemo(() => {
    const startIndex = (safeCurrentPage - 1) * PAGE_SIZE;
    return filteredTeams.slice(startIndex, startIndex + PAGE_SIZE);
  }, [filteredTeams, safeCurrentPage]);

  const handleCreateTeam = async (payload) => {
    const requestPayload = buildCreateTeamPayload(payload);
    const createTeamApiUrl = `${BASE_URL}${API_ENDPOINTS.team.create}`;

    logCreateTeamDebug("CREATE TEAM PAYLOAD:", requestPayload);
    logCreateTeamDebug("TEAM NUMBER:", requestPayload.teamNumber);
    logCreateTeamDebug("TEAM NAME:", requestPayload.teamName);
    logCreateTeamDebug(
      "REPORTING MANAGER:",
      payload?.reportingManagerName || requestPayload.reportingManagerId
    );
    logCreateTeamDebug("REPORTING MANAGER ID:", requestPayload.reportingManagerId);
    logCreateTeamDebug("ENGAGEMENT TYPE:", requestPayload.engagementType);
    logCreateTeamDebug("PROJECT ID:", requestPayload.projectId);
    logCreateTeamDebug("DEFAULT REPORTING DAYS:", requestPayload.reportingDays);
    logCreateTeamDebug("WEEKLY OFF DAYS:", payload.weeklyOffDays);
    logCreateTeamDebug("TEAM MEMBERS:", requestPayload.employeeIds);
    logCreateTeamDebug("CREATE TEAM API URL:", createTeamApiUrl);
    logCreateTeamDebug("CREATE TEAM API METHOD:", "POST");

    setIsSavingTeam(true);

    try {
      const response = await createTeam(requestPayload);

      logCreateTeamDebug("CREATE TEAM API RESPONSE:", response?.data ?? response);

      let teamId = normalizeTeamRecord(response?.data)?.teamId;
      if (teamId == null) {
        try {
          const teamsResponse = await getTeams({ cacheTTL: 0, dedupe: false });
          const createdTeam = normalizeCollection(teamsResponse.data)
            .map((item) => normalizeTeamRecord(item))
            .find((item) =>
              item &&
              String(item.teamNumber || "").trim().toUpperCase() === requestPayload.teamNumber &&
              String(item.teamName || "").trim().toLowerCase() === requestPayload.teamName.toLowerCase()
            );
          teamId = createdTeam?.teamId;
        } catch (error) {
          const message = extractApiErrorMessage(error, "Unable to resolve the created team's ID.");
          toastError(`Team created, but weekly off days could not be saved: ${message}`);
          await fetchTeams(undefined, { showLoading: false, cacheTTL: 0 });
          return response?.data ?? { created: true };
        }
      }

      const numericTeamId = Number(teamId);
      if (teamId == null || !Number.isInteger(numericTeamId) || numericTeamId <= 0) {
        toastError("Team created, but weekly off days could not be saved because its team ID was unavailable.");
        await fetchTeams(undefined, { showLoading: false, cacheTTL: 0 });
        return response?.data ?? { created: true };
      }

      let weeklyOffSaved = false;
      try {
        await updateTeamWeeklyOff({
          teamId: numericTeamId,
          weeklyOffDays: Array.isArray(payload.weeklyOffDays) ? payload.weeklyOffDays : []
        });
        weeklyOffSaved = true;
        notifyTeamDataChanged({ teamId: numericTeamId, reason: "weekly-off-updated" });
        toastSuccess("Team and weekly off days created successfully.");
      } catch (error) {
        const message = extractApiErrorMessage(error, "Weekly off days could not be saved.");
        toastError(`Team created, but weekly off days could not be saved: ${message}`);
      }
      if (!weeklyOffSaved) {
        await fetchTeams(undefined, { showLoading: false, cacheTTL: 0 });
      }

      return response?.data ?? { created: true };
    } catch (error) {
      logCreateTeamDebug("CREATE TEAM API ERROR:", error?.response?.data ?? error);
      toastError(extractApiErrorMessage(
        error,
        "Unable to create team or resolve its ID for weekly-off setup."
      ));
      return null;
    } finally {
      setIsSavingTeam(false);
    }
  };

  const handleExportTeams = async () => {
    if (isExportingTeams) {
      return;
    }

    setIsExportingTeams(true);

    try {
      const response = await exportTeams();
      const contentType = getDownloadContentType(response.headers);

      if (/json|text\/html|text\/plain/i.test(String(contentType || ""))) {
        const errorMessage = await getDownloadErrorMessage(
          { response },
          "Unable to export teams"
        );

        throw new Error(errorMessage);
      }

      const blob =
        response.data instanceof Blob
          ? response.data
          : new Blob([response.data], {
              type: contentType || TEAMS_EXPORT_MIME_TYPE
            });
      const fileName = extractDownloadFileName(
        response.headers,
        TEAMS_EXPORT_FALLBACK_FILE_NAME,
        contentType
      );
      const downloadUrl = window.URL.createObjectURL(blob);
      const downloadLink = document.createElement("a");

      downloadLink.href = downloadUrl;
      downloadLink.download = fileName;
      downloadLink.rel = "noopener";
      document.body.appendChild(downloadLink);
      downloadLink.click();
      downloadLink.remove();

      window.setTimeout(() => {
        window.URL.revokeObjectURL(downloadUrl);
      }, 1000);

      toastSuccess("Teams Excel export started");
    } catch (error) {
      const message =
        error instanceof Error && error.message
          ? error.message
          : await getDownloadErrorMessage(error, "Unable to export teams");

      toastError(message);
    } finally {
      setIsExportingTeams(false);
    }
  };

  const handleUploadReportingDays = async () => {
    if (isUploadingReportingDays) return;
    if (!reportingDaysFile) {
      toastError("Choose an Excel file before uploading.");
      return;
    }
    if (!reportingDaysFile.name.toLowerCase().endsWith(".xlsx")) {
      toastError("Choose an .xlsx Excel file.");
      return;
    }
    if (!reportingTemplateWeekStartDate || !reportingTemplateWeekEndDate ||
        reportingTemplateWeekEndDate < reportingTemplateWeekStartDate) {
      toastError("Select a valid week start and end date before uploading.");
      return;
    }

    setIsUploadingReportingDays(true);
    setReportingUploadSummary(null);
    try {
      const response = await uploadReportingDays(
        reportingDaysFile,
        dateInputToIsoDateTime(reportingTemplateWeekStartDate),
        dateInputToIsoDateTime(reportingTemplateWeekEndDate)
      );
      const result = response?.data || {};
      const successCount = Number(result.successCount ?? result.SuccessCount);
      const failureCount = Number(result.failureCount ?? result.FailureCount);
      const affectedTeamIds = [...new Set(
        (result.successfulRecords || result.SuccessfulRecords || [])
          .map((record) => record?.teamId ?? record?.TeamId)
          .filter((teamId) => teamId !== undefined && teamId !== null)
          .map(Number)
          .filter((teamId) => Number.isInteger(teamId) && teamId > 0)
      )];

      if (!Number.isFinite(successCount) || !Number.isFinite(failureCount)) {
        throw new Error("The upload response did not include row success and failure counts.");
      }

      let teamDefaultSyncWarnings = [];

      if (successCount > 0) {
        teamDefaultSyncWarnings = await syncBulkUploadDaysToTeamDefaults(
          result.successfulRecords || result.SuccessfulRecords || []
        );
        setReportingUploadSummary({ ...result, teamDefaultSyncWarnings });
        await fetchTeams(undefined, { showLoading: false, cacheTTL: 0 });
        notifyTeamDataChanged({
          reason: "all-teams-reporting-days-uploaded",
          teamIds: affectedTeamIds,
        });
      } else {
        setReportingUploadSummary(result);
      }

      if (failureCount > 0) {
        toastError(`${successCount} row(s) updated; ${failureCount} row(s) failed. Review the row details below.`);
      } else if (teamDefaultSyncWarnings.length > 0) {
        toastError("Reporting Days rows uploaded, but one or more team defaults could not be synchronized. Review the details below.");
      } else if (successCount > 0) {
        toastSuccess(result.message || result.Message || "All Teams Reporting Days uploaded successfully.");
        setReportingDaysFile(null);
        if (reportingDaysFileInputRef.current) reportingDaysFileInputRef.current.value = "";
      } else {
        toastError("The server did not accept any Reporting Days rows.");
      }
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to upload All Teams Reporting Days."));
    } finally {
      setIsUploadingReportingDays(false);
    }
  };

  const handleUploadTeamReportingDays = async () => {
    if (isUploadingTeamReportingDays) return;
    if (!Number.isInteger(numericTeamTemplateId) || numericTeamTemplateId <= 0) {
      toastError("Select an existing team before uploading.");
      return;
    }
    if (!teamReportingDaysFile || !teamReportingDaysFile.name.toLowerCase().endsWith(".xlsx")) {
      toastError("Choose an .xlsx Excel file before uploading.");
      return;
    }
    if (!teamTemplateWeekStartDate || !teamTemplateWeekEndDate ||
        teamTemplateWeekEndDate < teamTemplateWeekStartDate) {
      toastError("Select a valid week start and end date before uploading.");
      return;
    }

    setIsUploadingTeamReportingDays(true);
    setTeamReportingUploadSummary(null);
    try {
      const response = await uploadTeamReportingDays(
        numericTeamTemplateId,
        teamReportingDaysFile,
        dateInputToIsoDateTime(teamTemplateWeekStartDate),
        dateInputToIsoDateTime(teamTemplateWeekEndDate)
      );
      const result = response?.data || {};
      const updatedCount = Number(result.updatedCount ?? result.UpdatedCount);
      const failedCount = Number(result.failedCount ?? result.FailedCount);

      if (!Number.isFinite(updatedCount) || !Number.isFinite(failedCount)) {
        throw new Error("The upload response did not include updated and failed counts.");
      }

      let teamDefaultSyncWarnings = [];

      if (updatedCount > 0) {
        try {
          await syncTeamWiseUploadDaysToDefault(numericTeamTemplateId, result);
        } catch (error) {
          teamDefaultSyncWarnings = [extractApiErrorMessage(
            error,
            "Rows uploaded, but team default days could not be synchronized."
          )];
        }
        setTeamReportingUploadSummary({ ...result, teamDefaultSyncWarnings });
        await fetchTeams(undefined, { showLoading: false, cacheTTL: 0 });
        notifyTeamDataChanged({
          reason: "team-reporting-days-uploaded",
          teamIds: [numericTeamTemplateId],
        });
      }

      if (failedCount > 0) {
        toastError(`${updatedCount} row(s) updated for this team; ${failedCount} failed. Review the response details below.`);
      } else if (teamDefaultSyncWarnings.length > 0) {
        toastError("Reporting Days rows uploaded, but the team default was not synchronized. Review the details below.");
      } else if (updatedCount > 0) {
        toastSuccess(result.message || result.Message || "Team Reporting Days uploaded successfully.");
        setTeamReportingDaysFile(null);
        if (teamReportingDaysFileInputRef.current) teamReportingDaysFileInputRef.current.value = "";
      } else {
        setTeamReportingUploadSummary(result);
        toastError("The server did not update any Team Reporting Days rows.");
      }
    } catch (error) {
      toastError(extractApiErrorMessage(error, "Unable to upload Team-wise Reporting Days."));
    } finally {
      setIsUploadingTeamReportingDays(false);
    }
  };

  const handleDownloadReportingDaysTemplate = async () => {
    if (isDownloadingReportingDaysTemplate) return;
    if (!reportingTemplateWeekStartDate || !reportingTemplateWeekEndDate) {
      toastError("Select both week dates before downloading the template.");
      return;
    }
    if (reportingTemplateWeekStartDate > reportingTemplateWeekEndDate) {
      toastError("Week end date must be on or after the week start date.");
      return;
    }

    setIsDownloadingReportingDaysTemplate(true);
    try {
      const response = await downloadReportingDaysTemplate({
        params: {
          weekStartDate: reportingTemplateWeekStartDate,
          weekEndDate: reportingTemplateWeekEndDate,
        },
      });
      await saveReportingDaysTemplate(response, "All_Teams_Reporting_Days_Template.xlsx");
      toastSuccess("All Teams Reporting Days template downloaded.");
    } catch (error) {
      toastError(await getDownloadErrorMessage(error, "Unable to download Reporting Days template."));
    } finally {
      setIsDownloadingReportingDaysTemplate(false);
    }
  };

  const handleDownloadTeamReportingDaysTemplate = async () => {
    if (isDownloadingTeamReportingDaysTemplate) return;
    if (!Number.isInteger(numericTeamTemplateId) || numericTeamTemplateId <= 0) {
      toastError("Select a team before downloading the template.");
      return;
    }
    if (!teamTemplateWeekStartDate || !teamTemplateWeekEndDate ||
        teamTemplateWeekEndDate < teamTemplateWeekStartDate) {
      toastError("Select a valid week start and end date before downloading the template.");
      return;
    }

    setIsDownloadingTeamReportingDaysTemplate(true);
    try {
      const response = await downloadTeamReportingDaysTemplate({
        teamId: numericTeamTemplateId,
        weekStartDate: teamTemplateWeekStartDate,
        weekEndDate: teamTemplateWeekEndDate,
      });
      await saveReportingDaysTemplate(response, "Team_Reporting_Days_Template.xlsx");
      toastSuccess("Team Reporting Days template downloaded.");
    } catch (error) {
      toastError(await getDownloadErrorMessage(error, "Unable to download Team Reporting Days template."));
    } finally {
      setIsDownloadingTeamReportingDaysTemplate(false);
    }
  };

  if (isLoading) {
    return (
      <div className="teams-page">
        <div className="teams-header">
          <div className="teams-header-copy">
            <div className="teams-skeleton-title" />
            <div className="teams-skeleton-subtitle" />
          </div>

          <div className="teams-header-actions">
            <div className="teams-skeleton-badge" />
            <div className="teams-skeleton-button" />
          </div>
        </div>

        <div className="teams-toolbar">
          <div className="teams-skeleton-search" />
          <div className="teams-skeleton-note" />
        </div>

        <CardSkeleton count={3} variant="panel" />
      </div>
    );
  }

  return (
    <div className="teams-page">
      <div className="teams-header">
        <div className="teams-header-copy">
          <h2 className="teams-title">Teams</h2>
          <p className="teams-subtitle">
            Click a team to view members, project details and reporting days.
          </p>
        </div>

        <div className="teams-header-actions">
          <span className="teams-count-badge">
            <FaUsers />
            {teams.length} {teams.length === 1 ? "Team" : "Teams"}
          </span>

          <button
            type="button"
            className="teams-export-btn"
            onClick={handleExportTeams}
            disabled={isExportingTeams}
          >
            <FaFileExcel />
            {isExportingTeams ? "Exporting..." : "Export Excel"}
          </button>

          <div ref={uploadsMenuRef} style={{ position: "relative" }}>
            <button
              type="button"
              className="team-action-btn secondary"
              onClick={() => setIsUploadsMenuOpen((open) => !open)}
              aria-expanded={isUploadsMenuOpen}
              aria-haspopup="menu"
            >
              Uploads <FaChevronDown aria-hidden="true" />
            </button>
            {isUploadsMenuOpen && (
              <div
                role="menu"
                aria-label="Uploads"
                style={{
                  position: "absolute",
                  top: "calc(100% + 8px)",
                  right: 0,
                  zIndex: 20,
                  display: "grid",
                  gap: 4,
                  minWidth: 230,
                  padding: 8,
                  border: "1px solid var(--border-soft)",
                  borderRadius: 12,
                  background: "var(--bg-page)",
                  boxShadow: "var(--theme-shadow-lg)",
                }}
              >
                <button
                  type="button"
                  role="menuitem"
                  className="team-action-btn secondary"
                  style={{ justifyContent: "flex-start", width: "100%" }}
                  onClick={() => {
                    setIsUploadsMenuOpen(false);
                    setActiveReportingUpload("all-teams");
                  }}
                >
                  All Teams Reporting Days
                </button>
                <button
                  type="button"
                  role="menuitem"
                  className="team-action-btn secondary"
                  style={{ justifyContent: "flex-start", width: "100%" }}
                  onClick={() => {
                    setIsUploadsMenuOpen(false);
                    setActiveReportingUpload("team-wise");
                  }}
                >
                  Team-wise Reporting Days
                </button>
              </div>
            )}
          </div>

          {canEditTeams && (
            <button
              type="button"
              className="team-action-btn secondary teams-assign-weekends-btn"
              onClick={() => setIsAssignWeekendsOpen(true)}
            >
              <FaCalendarAlt />
              Assign Weekends
            </button>
          )}

          {canAddTeam && (
            <button
              type="button"
              className="teams-add-btn"
              onClick={() => setIsAddTeamOpen(true)}
            >
              <FaPlus />
              Add Team
            </button>
          )}
        </div>
      </div>

      {activeReportingUpload && (
        <section
          aria-labelledby="active-reporting-upload-title"
          style={{
            display: "grid",
            gap: 16,
            marginBottom: 20,
            padding: 18,
            border: "1px solid var(--border-soft)",
            borderRadius: 16,
            background: "var(--bg-page)",
            boxShadow: "var(--theme-shadow-sm)",
          }}
        >
          <header style={{ display: "flex", alignItems: "center", justifyContent: "space-between", gap: 12, flexWrap: "wrap" }}>
            <h2 id="active-reporting-upload-title" className="teams-title" style={{ fontSize: 20 }}>
              {activeReportingUpload === "all-teams" ? "All Teams Reporting Days" : "Team-wise Reporting Days"}
            </h2>
            <button
              type="button"
              className="team-action-btn secondary"
              onClick={closeReportingUploadPanel}
              disabled={isReportingUploadInProgress}
            >
              Back to Teams
            </button>
          </header>

          {activeReportingUpload === "all-teams" ? (
          <div style={{ display: "grid", justifyItems: "start", gap: 12 }}>
              <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: 12, width: "100%" }}>
                <div className="team-form-field">
                  <label htmlFor="reporting-template-week-start">Week Start Date</label>
                  <input
                    id="reporting-template-week-start"
                    className="team-form-input"
                    type="date"
                    value={reportingTemplateWeekStartDate}
                    onChange={(event) => {
                      setReportingTemplateWeekStartDate(event.target.value);
                      setReportingUploadSummary(null);
                    }}
                    required
                  />
                </div>
                <div className="team-form-field">
                  <label htmlFor="reporting-template-week-end">Week End Date</label>
                  <input
                    id="reporting-template-week-end"
                    className="team-form-input"
                    type="date"
                    value={reportingTemplateWeekEndDate}
                    min={reportingTemplateWeekStartDate || undefined}
                    onChange={(event) => {
                      setReportingTemplateWeekEndDate(event.target.value);
                      setReportingUploadSummary(null);
                    }}
                    required
                  />
                </div>
              </div>
              <button
                type="button"
                className="teams-export-btn"
                onClick={handleDownloadReportingDaysTemplate}
                disabled={isDownloadingReportingDaysTemplate}
              >
                {isDownloadingReportingDaysTemplate ? "Downloading..." : "Download All Teams Reporting Days Template"}
              </button>
              <div style={{ display: "flex", alignItems: "center", gap: 12, flexWrap: "wrap" }}>
                <label className="team-action-btn secondary" htmlFor="reporting-days-upload-file">
                  Choose Excel File
                </label>
                <span aria-live="polite">{reportingDaysFile?.name || "No file selected"}</span>
              </div>
              <input
                id="reporting-days-upload-file"
                ref={reportingDaysFileInputRef}
                type="file"
                accept=".xlsx"
                aria-label="Choose All Teams Reporting Days Excel file"
                style={{ display: "none" }}
                onChange={(event) => {
                  setReportingDaysFile(event.target.files?.[0] || null);
                  setReportingUploadSummary(null);
                  event.target.value = "";
                }}
              />
              <button
                type="button"
                className="team-action-btn"
                onClick={handleUploadReportingDays}
                disabled={!canEditTeams || !isAllTeamsReportingUploadValid || isUploadingReportingDays}
              >
                {isUploadingReportingDays ? "Uploading..." : "Upload All Teams Reporting Days"}
              </button>
            {!canEditTeams && <small>Team edit permission is required to upload.</small>}
            {reportingUploadSummary && (
              <section
                role={uploadFailureCount > 0 ? "alert" : "status"}
                style={{ width: "100%", padding: 14, border: "1px solid var(--border-soft)", borderRadius: 12 }}
              >
                <strong>Upload results</strong>
                <p style={{ margin: "8px 0" }}>
                  {uploadSuccessCount} row(s) updated across {successfulTeamIds.length} team(s); {uploadFailureCount} row(s) failed.
                </p>
                {(reportingUploadSummary.teamDefaultSyncWarnings || []).map((warning, index) => (
                  <p key={`team-default-warning-${index}`} role="alert" style={{ margin: "8px 0", color: "var(--danger, #b42318)" }}>
                    {warning}
                  </p>
                ))}
                {successfulTeamLabels.length > 0 && (
                  <p style={{ margin: "8px 0" }}>
                    Updated teams: {successfulTeamLabels.join(", ")}
                  </p>
                )}
                {uploadFailureCount > 0 && uploadFailedRecords.length > 0 && (
                  <div style={{ maxHeight: 220, overflowY: "auto" }}>
                    <ul style={{ margin: 0, paddingLeft: 20 }}>
                      {uploadFailedRecords.slice(0, 25).map((record, index) => (
                        <li key={`${record?.rowNumber ?? record?.RowNumber ?? "row"}-${index}`}>
                          Row {record?.rowNumber ?? record?.RowNumber ?? "—"}
                          {record?.employeeId || record?.EmployeeId ? ` · ${record.employeeId || record.EmployeeId}` : ""}
                          {record?.teamId || record?.TeamId ? ` · Team ${record.teamId || record.TeamId}` : ""}
                          {`: ${record?.error || record?.Error || "Upload validation failed."}`}
                        </li>
                      ))}
                    </ul>
                    {uploadFailedRecords.length > 25 && (
                      <small>Showing 25 of {uploadFailedRecords.length} failed rows.</small>
                    )}
                  </div>
                )}
              </section>
            )}
          </div>
          ) : (
            <div style={{ display: "grid", justifyItems: "start", gap: 12 }}>
              <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(200px, 1fr))", gap: 12, width: "100%" }}>
                <div className="team-form-field">
                  <label htmlFor="team-reporting-days-team">Team</label>
                  <select
                    id="team-reporting-days-team"
                    className="team-form-input"
                    value={teamTemplateId}
                    onChange={(event) => {
                      setTeamTemplateId(event.target.value);
                      setTeamReportingUploadSummary(null);
                    }}
                    required
                  >
                    <option value="">Select a team</option>
                    {teams.map((team) => {
                      const id = getTeamIdValue(team);
                      if (!id || !Number.isInteger(Number(id))) return null;
                      return (
                        <option key={String(id)} value={String(id)}>
                          {team.teamNumber || team.teamName || `Team ${id}`}
                        </option>
                      );
                    })}
                  </select>
                </div>
                <div className="team-form-field">
                  <label htmlFor="team-reporting-week-start">Week Start Date</label>
                  <input
                    id="team-reporting-week-start"
                    className="team-form-input"
                    type="date"
                    value={teamTemplateWeekStartDate}
                    onChange={(event) => {
                      setTeamTemplateWeekStartDate(event.target.value);
                      setTeamReportingUploadSummary(null);
                    }}
                    required
                  />
                </div>
                <div className="team-form-field">
                  <label htmlFor="team-reporting-week-end">Week End Date</label>
                  <input
                    id="team-reporting-week-end"
                    className="team-form-input"
                    type="date"
                    min={teamTemplateWeekStartDate || undefined}
                    value={teamTemplateWeekEndDate}
                    onChange={(event) => {
                      setTeamTemplateWeekEndDate(event.target.value);
                      setTeamReportingUploadSummary(null);
                    }}
                    required
                  />
                </div>
              </div>
              <button
                type="button"
                className="teams-export-btn"
                onClick={handleDownloadTeamReportingDaysTemplate}
                disabled={isDownloadingTeamReportingDaysTemplate}
              >
                {isDownloadingTeamReportingDaysTemplate ? "Downloading..." : "Download Team Reporting Days Template"}
              </button>
              <div style={{ display: "flex", alignItems: "center", gap: 12, flexWrap: "wrap" }}>
                <label className="team-action-btn secondary" htmlFor="team-reporting-days-upload-file">
                  Choose Excel File
                </label>
                <span aria-live="polite">{teamReportingDaysFile?.name || "No file selected"}</span>
              </div>
              <input
                id="team-reporting-days-upload-file"
                ref={teamReportingDaysFileInputRef}
                type="file"
                accept=".xlsx"
                aria-label="Choose Team Reporting Days Excel file"
                style={{ display: "none" }}
                onChange={(event) => {
                  setTeamReportingDaysFile(event.target.files?.[0] || null);
                  setTeamReportingUploadSummary(null);
                  event.target.value = "";
                }}
              />
              <button
                type="button"
                className="team-action-btn"
                onClick={handleUploadTeamReportingDays}
                disabled={!canEditTeams || !isTeamWiseReportingUploadValid || isUploadingTeamReportingDays}
              >
                {isUploadingTeamReportingDays ? "Uploading..." : "Upload Team-wise Reporting Days"}
              </button>
              {!canEditTeams && <small>Team edit permission is required to upload.</small>}
              {teamReportingUploadSummary && (
                <section
                  role={teamWiseFailureCount > 0 ? "alert" : "status"}
                  style={{ width: "100%", padding: 14, border: "1px solid var(--border-soft)", borderRadius: 12 }}
                >
                  <strong>Upload results</strong>
                  <p style={{ margin: "8px 0" }}>
                    {teamWiseUpdatedCount} row(s) updated for {teamReportingUploadSummary.teamNumber || `team ${numericTeamTemplateId}`}; {teamWiseFailureCount} failed.
                  </p>
                  {(teamReportingUploadSummary.teamDefaultSyncWarnings || []).map((warning, index) => (
                    <p key={`team-default-warning-${index}`} role="alert" style={{ margin: "8px 0", color: "var(--danger, #b42318)" }}>
                      {warning}
                    </p>
                  ))}
                  {teamWiseFailedEmployees.length > 0 && (
                    <ul style={{ margin: 0, paddingLeft: 20 }}>
                      {teamWiseFailedEmployees.slice(0, 25).map((employee, index) => (
                        <li key={`${typeof employee === "string" ? employee : employee?.employeeId || "employee"}-${index}`}>
                          {typeof employee === "string"
                            ? employee
                            : `${employee?.employeeId || employee?.EmployeeId || "Employee"}${employee?.error || employee?.Error ? `: ${employee.error || employee.Error}` : ""}`}
                        </li>
                      ))}
                    </ul>
                  )}
                </section>
              )}
            </div>
          )}
        </section>
      )}

      <div className="teams-toolbar">
        <label className="teams-search-wrap" htmlFor="teams-search">
          <FaSearch className="teams-search-icon" aria-hidden="true" />

          <input
            id="teams-search"
            className="teams-search-input"
            type="search"
            value={searchTerm}
            onChange={(event) => setSearchTerm(event.target.value)}
            placeholder="Search teams, manager, project or members"
          />
        </label>

      </div>

      {filteredTeams.length === 0 ? (
        <EmptyState
          className="teams-empty-state"
          message={
            searchTerm.trim() ? "No teams match your search." : "No teams available."
          }
        />
      ) : (
        <>
          <div className="teams-grid">
            {paginatedTeams.map((team) => (
              <TeamCard
                key={team.teamId || team.id}
                team={team}
                onClick={() => {
                  const teamRouteId = team.teamId ?? team.id;
                  if (!teamRouteId) {
                    return;
                  }

                  navigate(`/teams/${teamRouteId}`, {
                    state: {
                      team,
                      fromTeamsListing: true,
                      teamsListingState: currentTeamsListingState
                    }
                  });
                }}
              />
            ))}
          </div>

          <AppPagination
            totalItems={filteredTeams.length}
            currentPage={safeCurrentPage}
            pageSize={PAGE_SIZE}
            onPageChange={setCurrentPage}
            itemLabel="teams"
          />
        </>
      )}

      <AddTeamModal
        key={isAddTeamOpen ? "open" : "closed"}
        open={isAddTeamOpen}
        onClose={() => setIsAddTeamOpen(false)}
        onCreate={handleCreateTeam}
        onOpenExistingTeam={(teamId) => {
          setIsAddTeamOpen(false);
          if (teamId) {
            navigate(`/teams/${teamId}`, {
              state: {
                fromTeamsListing: true,
                teamsListingState: currentTeamsListingState
              }
            });
          }
        }}
        saving={isSavingTeam}
      />
      {canEditTeams && (
        <AssignWeekendsModal
          open={isAssignWeekendsOpen}
          onClose={() => setIsAssignWeekendsOpen(false)}
        />
      )}
    </div>
  );
}

export default Teams;
