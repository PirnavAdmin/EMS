import api from "../api/axiosInstance";
import { API_ENDPOINTS } from "../api/endpoints";

const createReportingDaysFormData = (file, weekStartDate, weekEndDate) => {
  const formData = new FormData();
  formData.append("file", file);
  formData.append("weekStartDate", weekStartDate);
  formData.append("weekEndDate", weekEndDate);
  return formData;
};

export const getTeams = (config = {}) =>
  api.get(API_ENDPOINTS.team.list, config);

export const getTeamById = (teamId, config = {}) =>
  api.get(API_ENDPOINTS.team.byId(teamId), config);

export const createTeam = (payload, config = {}) =>
  api.post(API_ENDPOINTS.team.create, payload, config);

export const exportTeams = (config = {}) =>
  api.get(API_ENDPOINTS.team.export, {
    ...config,
    responseType: "blob",
  });

export const updateTeam = (payload, config = {}) =>
  api.put(API_ENDPOINTS.team.update, payload, config);

export const deleteTeam = (teamId, config = {}) =>
  api.delete(API_ENDPOINTS.team.delete(teamId), config);

export const addTeamMembers = (payload, config = {}) =>
  api.post(API_ENDPOINTS.team.addMembers, payload, config);

export const removeTeamMember = (teamId, employeeId, config = {}) =>
  api.delete(API_ENDPOINTS.team.removeMember(teamId, employeeId), config);

export const updateTeamReportingDays = (payload, config = {}) =>
  api.put(API_ENDPOINTS.team.updateReportingDays, payload, config);

export const uploadReportingDays = (file, weekStartDate, weekEndDate, config = {}) =>
  api.post(
    API_ENDPOINTS.team.uploadReportingDays,
    createReportingDaysFormData(file, weekStartDate, weekEndDate),
    config
  );

export const uploadTeamReportingDays = (
  teamId,
  file,
  weekStartDate,
  weekEndDate,
  config = {}
) => {
  return api.post(
    API_ENDPOINTS.team.uploadTeamReportingDays,
    createReportingDaysFormData(file, weekStartDate, weekEndDate),
    {
    ...config,
    params: {
      ...(config.params || {}),
      teamId,
    },
    }
  );
};

export const downloadReportingDaysTemplate = (config = {}) =>
  api.get(API_ENDPOINTS.team.downloadReportingDaysTemplate, {
    ...config,
    responseType: "blob",
    dedupe: false,
  });

export const downloadTeamReportingDaysTemplate = (params, config = {}) =>
  api.get(API_ENDPOINTS.team.downloadTeamReportingDaysTemplate, {
    ...config,
    params: {
      ...(config.params || {}),
      ...params,
    },
    responseType: "blob",
    dedupe: false,
  });

export const updateTeamWeeklyOff = (payload, config = {}) =>
  api.put(API_ENDPOINTS.team.updateWeeklyOff, payload, config);

export const updateTeamMemberOverride = (payload, config = {}) =>
  api.put(API_ENDPOINTS.team.memberOverride, payload, config);

export const getAvailableTeamEmployees = (config = {}) =>
  api.get(API_ENDPOINTS.team.availableEmployees, config);

export const getTeamManagers = (config = {}) =>
  api.get(API_ENDPOINTS.team.managers, config);

export const getTeamProjects = (config = {}) =>
  api.get(API_ENDPOINTS.team.projects.list, config);

export const getMyTeam = (config = {}) =>
  api.get(API_ENDPOINTS.team.myTeam, config);
