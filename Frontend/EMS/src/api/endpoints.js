import { BASE_URL, SERVER_URL } from "./config.js";

/** Base path prefix for all Logistics Suite backend routes (/api/logistics/*). */
const LOGISTICS_BASE = "/logistics";

const normalizePath = (path) =>
    String(path)
        .replace(/\\/g, "/")
        .replace(/^\/+/, "")
        .replace(/\/{2,}/g, "/");

const encodePathSegment = (value) => encodeURIComponent(String(value ?? "").trim());

const isUnsafeLocalPath = (value) => {
    const normalizedValue = String(value || "").trim();

    if (!normalizedValue) {
        return false;
    }

    if (/^file:/i.test(normalizedValue)) {
        return true;
    }

    if (/^[a-zA-Z]:[\\/]/.test(normalizedValue)) {
        return true;
    }

    if (/^\\\\/.test(normalizedValue)) {
        return true;
    }

    return false;
};

const isAdminChangePasswordRole = (role = "") => {
    const normalizedRole = String(role ?? "")
        .trim()
        .toLowerCase()
        .replace(/[\s_-]+/g, "");

    return normalizedRole === "admin" || normalizedRole === "superadmin";
};
export const API = {
    PUBLIC: {
        LANDING_LOGO: "/landing/logo",
    },

    // ================= AUTH =================
    AUTH: {
        SUPER_ADMIN_LOGIN: "/SuperAdmin/login",
        ADMIN_LOGIN: "/Admin/login",
        USER_LOGIN: "/user/login",
        REGISTER: "/user/register",
        ADMIN: {
            FORGOT_PASSWORD: "/Admin/forgot-password",
            VERIFY_OTP: "/Admin/verify-otp",
            RESET_PASSWORD: "/Admin/reset-password",
            CHANGE_PASSWORD: "/Admin/change-password",
        },
        USER: {
            FORGOT_PASSWORD: "/User/forgot-password",
            VERIFY_OTP: "/User/verify-otp",
            RESET_PASSWORD: "/User/reset-password",
        },
        EMPLOYEES: {
            CHANGE_PASSWORD: "/Employees/change-password",
        },
    },

    // ================= DASHBOARD =================
    DASHBOARD: {
        SUPER_ADMIN: "/SuperAdmin/dashboard",
        ADMIN: "/dashboard",
        USER: "/user-dashboard",
    },

    // ================= SUPER ADMIN =================
    // SUPER_ADMIN: {
    //   LOGIN: "/SuperAdmin/login",
    //   DASHBOARD: "/SuperAdmin/dashboard",
    // },

    // ================= ADMIN MANAGEMENT =================
    // ADMIN: {
    //   CREATE: "/Admin",
    //   LIST: "/Admin",
    //   UPDATE_STATUS: (adminId) => `/Admin/${adminId}/status`,
    // },

    // ================= ADMIN PERMISSIONS =================
    // ADMIN_PERMISSION: {
    //   SAVE: "/AdminPermission/save",
    //   GET: (adminId) => `/AdminPermission/${adminId}`,
    //   ALLOWED_MODULES: "/AdminPermission/allowed-modules",
    // },

    // ================= ADMIN SUBSCRIPTIONS =================
    // ADMIN_SUBSCRIPTION: {
    //   CREATE: "/AdminSubscription",
    //   LIST: "/AdminSubscription",
    //   GET_BY_ADMIN: (adminId) => `/AdminSubscription/${adminId}`,
    //   UPDATE: (adminId) => `/AdminSubscription/${adminId}`,
    //   USAGE: (adminId) => `/AdminSubscription/${adminId}/usage`,
    // },

    // ================= SUPER ADMIN =================
    SUPER_ADMIN: {
        LOGIN: "/SuperAdmin/login",
        DASHBOARD: "/SuperAdmin/dashboard",
        ENHANCED_DASHBOARD: "/SuperAdmin/dashboard/enhanced",
        ADMINS: "/SuperAdmin/admins",
        ADMIN_BY_ID: (adminId) => `/SuperAdmin/admins/${adminId}`,
        ASSIGN_ADMIN_ORGANIZATION: (adminId) => `/SuperAdmin/admins/${adminId}/assign-organization`,
        AUDIT_LOGS_PERMISSION: (adminId) => `/SuperAdmin/admins/${adminId}/audit-logs-permission`,
        UPDATE_ADMIN_STATUS: (adminId) => `/SuperAdmin/admins/${adminId}/status`,
        ROLES: "/SuperAdmin/roles",
        ROLE_BY_ID: (roleId) => `/SuperAdmin/roles/${roleId}`,
        UPDATE_ROLE_STATUS: (roleId) => `/SuperAdmin/roles/${roleId}/status`,
        ROLE_USERS: (roleId) => `/SuperAdmin/roles/${roleId}/users`,
        SETTINGS: "/SuperAdmin/settings",
        LANDING_LOGO: "/SuperAdmin/landing/logo",
        LANDING_CONTACT_EMAIL: "/Settings/landing-page-contact",
        BRANDING_LOGO: "/SuperAdmin/branding/logo",
        SEARCH: "/SuperAdmin/search",
        NOTIFICATIONS: "/SuperAdmin/notifications",
        NOTIFICATIONS_UNREAD_COUNT: "/SuperAdmin/notifications/unread-count",
        NOTIFICATION_READ: (notificationId) => `/SuperAdmin/notifications/${notificationId}/read`,
        NOTIFICATIONS_READ_ALL: "/SuperAdmin/notifications/read-all",
        ORGANIZATIONS: {
            LIST: "/SuperAdmin/organizations",
            CREATE: "/SuperAdmin/organizations",
            BY_ID: (organizationId) => `/SuperAdmin/organizations/${organizationId}`,
            ASSIGNABLE_ADMINS: (organizationId) => `/SuperAdmin/organizations/${organizationId}/assignable-admins`,
            UPDATE_STATUS: (organizationId) => `/SuperAdmin/organizations/${organizationId}/status`,
            SUBSCRIPTION: (organizationId) => `/SuperAdmin/organizations/${organizationId}/subscription`,
            SUBSCRIPTION_USAGE: (organizationId) => `/SuperAdmin/organizations/${organizationId}/subscription/usage`,
            SUBSCRIPTIONS: "/SuperAdmin/organizations/subscriptions",
            EMPLOYEES: (organizationId) => `/SuperAdmin/organizations/${organizationId}/employees`,
            EMPLOYEE_BY_ID: (organizationId, employeeId) => `/SuperAdmin/organizations/${organizationId}/employees/${encodePathSegment(employeeId)}`,
            UPDATE_EMPLOYEE_STATUS: (organizationId, employeeId) => `/SuperAdmin/organizations/${organizationId}/employees/${encodePathSegment(employeeId)}/status`,
        },
    },

    // ================= ADMIN MANAGEMENT =================
    ADMIN: {
        CREATE: "/Admin",
        LIST: "/Admin",
        UPDATE_STATUS: (adminId) => `/Admin/${adminId}/status`,
    },

    // ================= ADMIN PERMISSIONS =================
    ADMIN_PERMISSION: {
        SAVE: "/AdminPermission/save",
        GET: (adminId) => `/AdminPermission/${adminId}`,
        CATALOG: "/AdminPermission/catalog",
        AUDIT_LOGS: (adminId) => `/AdminPermission/${adminId}/audit-logs`,
        AUDIT_LOGS_STATUS: (adminId) => `/AdminPermission/${adminId}/audit-logs-status`,
        ALLOWED_MODULES: "/AdminPermission/allowed-modules",
    },

    // ================= ADMIN SUBSCRIPTIONS =================
    ADMIN_SUBSCRIPTION: {
        CREATE: "/AdminSubscription",
        LIST: "/AdminSubscription",
        GET_BY_ADMIN: (adminId) => `/AdminSubscription/${adminId}`,
        UPDATE: (adminId) => `/AdminSubscription/${adminId}`,
        USAGE: (adminId) => `/AdminSubscription/${adminId}/usage`,
    },


    // ================= ATTENDANCE =================
    ATTENDANCE: {
        CHECKIN: "/Attendance/checkin",
        CHECKOUT: "/Attendance/checkout",

        START_BREAK: "/Attendance/start-break",
        END_BREAK: "/Attendance/end-break",

        WEEKLY: "/Attendance/weekly",
        PREVIOUS_WEEK: "/Attendance/previous-week",
        CURRENT_MONTH: "/Attendance/current-month",
        PREVIOUS_MONTH: "/Attendance/previous-month",
        MONTH: "/Attendance/month",
        MONTHLY: "/Attendance/monthly",
        TODAY: "/Attendance/today",
        UPDATE: "/Attendance/admin/update-attendance",
        DOWNLOAD_MONTHLY: "/Attendance/admin/download-monthly",
        DOWNLOAD_WEEKLY: "/Attendance/admin/download-weekly",
        DOWNLOAD_DAILY: "/Attendance/admin/download-daily",
        STATS_TODAY: "/Attendance/stats/today",
        STATS_YEAR: "/Attendance/stats/year",
        USER_DASHBOARD_OVERVIEW: "/Attendance/dashboard-attendance",
        ADMIN_DASHBOARD_OVERVIEW: "/Attendance/admin-dashboard-overview",
        RUN_ABSENT: "/Attendance/run/absent-check",
        RUN_MISSING: "/Attendance/run/missing-checkout",
        UPLOAD_MONTHLY: "/Attendance/admin/upload-monthly",

        WORKING_HOURS: (employeeId) =>
            `/Attendance/working-hours/${employeeId}`,
    },

    // ================= FACE RECOGNITION =================
    FACE_RECOGNITION: {
        STATUS: "/FaceRecognition/status",
        CREATE_SESSION: "/FaceRecognition/create-session",
        COMPLETE_LIVENESS: "/FaceRecognition/complete-liveness",
        REGISTER: "/FaceRecognition/register",
        VERIFY: "/FaceRecognition/verify",
        HISTORY: "/FaceRecognition/history",
        RE_REGISTER: "/FaceRecognition/re-register",
        REVOKE: "/FaceRecognition/revoke",
        ADMIN_PROFILES: "/FaceRecognition/admin/profiles",
        ADMIN_LOGS: "/FaceRecognition/admin/logs",
        ADMIN_ALTERNATIVE_ATTENDANCE: "/FaceRecognition/admin/alternative-attendance",
    },

    // ================= ADMIN NOTIFICATIONS =================
    ADMIN_NOTIFICATION: {
        LIST: "/admin-notifications",
        COUNT: "/admin-notifications/count",
        READ: (id) => `/admin-notifications/read/${id}`,
        READ_ALL: "/admin-notifications/read-all",
    },

    // ================= USER NOTIFICATIONS =================
    USER_NOTIFICATION: {
        LIST: "/user-notifications",
        READ: (id) => `/user-notifications/${id}/read`,
        MARK_ALL: "/user-notifications/mark-all",
    },

    // ================= ASSETS =================
    ASSETS: {
        LIST: "/Assets",
        CREATE: "/Assets",
        GET_BY_ID: (id) => `/Assets/${id}`,
        UPDATE: (id) => `/Assets/${id}`,
        DELETE: (id) => `/Assets/${id}`,
    },

    // ================= BRANCHES =================
    BRANCHES: {
        LIST: "/Branches",
        CREATE: "/Branches",
        UPDATE: (id) => `/Branches/${id}`,
        DELETE: (id) => `/Branches/${id}`,
    },

    // ================= CLIENTS =================
    CLIENTS: {
        LIST: "/Clients",
        CREATE: "/Clients",
        GET_BY_NAME: (name) => `/Clients/by-name/${name}`,
        PROJECTS: (id) => `/Clients/${id}/projects`,
        UPDATE: (name) => `/Clients/${name}`,
        DELETE: (name) => `/Clients/${name}`,
    },

    // ================= DEPARTMENTS =================
    DEPARTMENTS: {
        LIST: "/Departments",
        ROOTS: "/Departments/roots",
        CHILDREN: (parentId) => `/Departments/children/${parentId}`,
        GROUPED: "/Departments/grouped",
        TREE: "/Departments/tree",
        CREATE: "/Departments",
        GET_BY_ID: (id) => `/Departments/${id}`,
        UPDATE: (id) => `/Departments/${id}`,
        DELETE: (id) => `/Departments/${id}`,
    },

    // ================= EMPLOYEES =================
    EMPLOYEES: {
        LIST: "/Employees",
        CREATE: "/Employees",
        UPDATE: (id) => `/Employees/${id}`,
        DELETE: (id) => `/Employees/${id}`,
        DOWNLOAD_FULL_MASTER: "/Employees/download-full-master",
        DOWNLOAD_EMPLOYEE_TEMPLATE: "/Employees/download-employee-template",
        BULK_UPLOAD: "/Employees/bulk-upload",
        UPCOMING_BIRTHDAYS: "/Employees/upcoming-birthdays",
        ROLES_BY_DEPARTMENT: "/Employees/roles-by-department",
        EXPORT_PROFILE_PDF: (employeeId) =>
            `/Employees/export-profile-pdf/${employeeId}`,
    },

    // ================= EMPLOYEE FULL DETAILS =================
    EMPLOYEE_FULL: {
        MY_DETAILS: "/EmployeeFullDetail/my-details",
        UPDATE_MY: "/EmployeeFullDetail/my-details",
        GET_BY_ID: (id) => `/EmployeeFullDetail/${id}`,
    },

    // ================= EMPLOYEE PERSONAL =================
    EMPLOYEE_PERSONAL: {
        // Kept lowercase to match the current working backend path used by the app.
        CREATE: "/employeepersonalinfo",
        LIST: "/employeepersonalinfo",
        GET_BY_ID: (id) => `/employeepersonalinfo/${encodePathSegment(id)}`,
        UPDATE: (id) => `/employeepersonalinfo/${encodePathSegment(id)}`,
        DELETE: (id) => `/employeepersonalinfo/${encodePathSegment(id)}`,
    },

    // ================= BANK DETAILS =================
    BANK: {
        CREATE: "/EmployeeBankDetails",
        LIST: "/EmployeeBankDetails",
        UPDATE: (id) => `/EmployeeBankDetails/${id}`,
        DELETE: (id) => `/EmployeeBankDetails/${id}`,
    },

    EMPLOYEE_SALARY_STRUCTURE: {
        CREATE: "/EmployeeSalaryStructure",
        GET_BY_EMPLOYEE: (employeeId) =>
            `/EmployeeSalaryStructure/${encodePathSegment(employeeId)}`,
        UPDATE: (id) =>
            `/EmployeeSalaryStructure/${encodePathSegment(id)}`,
    },

    // ================= EDUCATION =================
    EDUCATION: {
        CREATE: "/EmployeeEducation",
        GET_BY_ID: (id) => `/EmployeeEducation/${id}`,
        UPDATE: (id) => `/EmployeeEducation/${id}`,
        DELETE: (id) => `/EmployeeEducation/${id}`,
    },

    // ================= EXPERIENCE =================
    EXPERIENCE: {
        CREATE: "/EmployeeExperience",
        UPDATE: (id) => `/EmployeeExperience/${id}`,
        DELETE: (id) => `/EmployeeExperience/${id}`,
    },
    //================== EMPLOYEE DOCUMENTS =================
    EMPLOYEE_DOCUMENTS: {
        UPLOAD: "/EmployeeDocuments/upload",

        GET_BY_EMPLOYEE: (employeeId) =>
            `/EmployeeDocuments/${employeeId}`,

        DELETE: (id) =>
            `/EmployeeDocuments/${id}`,

        VIEW: (id) =>
            `/EmployeeDocuments/view/${id}`,

        DOWNLOAD: (id) =>
            `/EmployeeDocuments/download/${id}`,

        VERIFY: (id) =>
            `/EmployeeDocuments/verify/${id}`,

        REJECT: (id) =>
            `/EmployeeDocuments/reject/${id}`,

        CHECKLIST: (employeeId) =>
            `/EmployeeDocuments/checklist/${employeeId}`,
    },
    //================== ONBOARDING =================
    ONBOARDING_PERSONAL_INFO: {
        LIST: "/OnboardingPersonalInfo",
        CREATE: "/OnboardingPersonalInfo",
        GET_BY_ID: (onboardingId) => `/OnboardingPersonalInfo/${onboardingId}`,
        UPDATE: (onboardingId) => `/OnboardingPersonalInfo/${onboardingId}`,
        DELETE: (onboardingId) => `/OnboardingPersonalInfo/${onboardingId}`,
    },
    ONBOARDING_EDUCATION: {
        LIST: "/OnboardingEducation",
        CREATE: "/OnboardingEducation",
        GET_BY_ID: (onboardingId) => `/OnboardingEducation/${onboardingId}`,
        UPDATE: (onboardingId) => `/OnboardingEducation/${onboardingId}`,
    },
    ONBOARDING_EXPERIENCE: {
        LIST: "/OnboardingExperience",
        CREATE: "/OnboardingExperience",
        GET_BY_ID: (onboardingId) => `/OnboardingExperience/${onboardingId}`,
        UPDATE: (onboardingId) => `/OnboardingExperience/${onboardingId}`,
    },
    ONBOARDING_DOCUMENTS: {
        UPLOAD: "/OnboardingDocuments/upload",
        GET_BY_ONBOARDING: (onboardingId) => `/OnboardingDocuments/${onboardingId}`,
        GET_BY_ID: (id) => `/OnboardingDocuments/${id}`,
        DOWNLOAD: (id) => `/OnboardingDocuments/download/${id}`,
        DELETE: (id) => `/OnboardingDocuments/${id}`,
    },
    //================== EMPLOYEE AGREEMENTS =================
    AGREEMENTS: {
        UPLOAD: "/Agreement/upload",
        SIGN: "/Agreement/sign",
        ADMIN_STATUS: "/Agreement/GetAllAgreements",
        MY_AGREEMENTS: "/Agreement/myagreements",

        // Privacy Policy preview - no parameters
        PREVIEW: "/Agreement/preview",

        VIEW_AGREEMENT: (id) => `/Agreement/view/${id}`,
        VIEW_SIGNED: (id) => `/Agreement/ViewSigned/${id}`,
        DOWNLOAD_SIGNED: (id) => `/Agreement/DownloadSigned/${id}`,
        PENDING: (employeeId) => `/Agreement/Pending/${employeeId}`,
        SIGNED: (employeeId) => `/Agreement/Signed/${employeeId}`,
        DOWNLOAD: (id) => `/Agreement/download/${id}`,
        FILE_PATH: (id) => `/Agreement/filepath/${id}`,
    },
    // ================= LEAVE =================
    LEAVE: {
        CREATE: "/EmployeeLeave",
        LIST: "/EmployeeLeave",
        ALL: "/EmployeeLeave/all",
        APPROVE: (id) => `/EmployeeLeave/approve-reject/${id}`,
        REVOKE: (id) => `/EmployeeLeave/revoke/${id}`,
        BALANCE: "/EmployeeLeave/balance",
        UPDATE_STATUS: (id) => `/EmployeeLeave/update-status/${id}`,
        employeeLeaveDetails: (employeeId) =>
            `/EmployeeLeave/employee-leave-details/${employeeId}`,
        DELETE: (id) => `/EmployeeLeave/${id}`,
        CANCEL: (id) => `/EmployeeLeave/cancel/${id}`,
        APPLY: "/EmployeeLeave/apply",
        MY_LEAVES: "/EmployeeLeave/my-leaves",
    },

    // ================= WFH =================
    WFH: {
        APPLY: "/EmployeeLeave/apply-wfh",
        ALL: "/EmployeeLeave/all-wfh",
        MY: "/EmployeeLeave/my-wfh",
        UPDATE_STATUS: (id) => `/EmployeeLeave/update-wfh-status/${id}`,
        REVOKE: (id) => `/EmployeeLeave/revoke-wfh/${id}`,
        CANCEL: (id) => `/EmployeeLeave/cancel-wfh/${id}`,
    },

    // ================= SETTINGS =================
    SETTINGS: {
        EMAIL: "/Settings/email",
        EMAIL_SENDERS: "/Settings/email-senders",
        EMAIL_SENDER: (id) => `/Settings/email-senders/${id}`,
        EMAIL_PURPOSE_MAPPINGS: "/Settings/email-purpose-mappings",
        ATTENDANCE: "/Settings/attendance",
        LEAVE: "/Settings/leave",
        WFH: "/Settings/wfh",
        NOTIFICATION_EMPLOYEES: "/Settings/notification-employees",
        COMPANY: "/Settings/company",
        NOTIFICATION: "/Settings/notification",
        GENERAL: "/Settings/general",
        POLICIES: "/Settings/policies",
        POLICY: (type) => `/Settings/policy/${type}`,
        UPDATE_POLICY: "/Settings/policy",
        BRANDING: "/Settings/branding",
        BRANDING_UPLOAD: "/Settings/branding/logo",
    },

    // ================= HRMS SETTINGS =================
    APPRAISAL: {
        LIST: "/Appraisal",
        CREATE: "/Appraisal",
        BY_EMPLOYEE: (employeeId) => `/Appraisal/${employeeId}`,
        MANAGER_REVIEW: (id) => `/Appraisal/manager-review/${id}`,
        HR_REVIEW: (id) => `/Appraisal/hr-review/${id}`,
        DELETE: (id) => `/Appraisal/${id}`,
    },

    APPRAISAL_SALARY: {
        BY_APPRAISAL: (employeeId, appraisalId) => `/AppraisalSalary/${employeeId}/${appraisalId}`,
        SAVE: "/AppraisalSalary/save",
        GENERATE_LETTER: (appraisalId) => `/AppraisalSalary/generate-letter/${appraisalId}`,
        DOWNLOAD: (appraisalId) => `/AppraisalSalary/download/${appraisalId}`,
        SEND_EMAIL: (appraisalId) => `/AppraisalSalary/send-email/${appraisalId}`,
    },

    EMPLOYEE_CLEARANCE: {
        CREATE: "/EmployeeClearance/create",
        DEPARTMENT: "/EmployeeClearance/department",
        BY_RESIGNATION: (resignationId) => `/EmployeeClearance/resignation/${resignationId}`,
        PENDING: "/EmployeeClearance/pending",
        COMPLETED: "/EmployeeClearance/completed",
    },

    EMPLOYEE_GOAL: {
        LIST: "/EmployeeGoal",
        CREATE: "/EmployeeGoal",
        BY_EMPLOYEE: (employeeId) => `/EmployeeGoal/${employeeId}`,
        UPDATE: (id) => `/EmployeeGoal/${id}`,
        DELETE: (id) => `/EmployeeGoal/${id}`,
    },

    EMPLOYEE_RESIGNATION: {
        EMPLOYEE_RESIGNATION: "/employee/resignation",
        APPLY: "/EmployeeResignation/apply",
        UPDATE: "/EmployeeResignation/update",
        DELETE: (resignationId) => `/EmployeeResignation/${resignationId}`,
        BY_ID: (resignationId) => `/EmployeeResignation/${resignationId}`,
        LIST: "/EmployeeResignation",
        BY_EMPLOYEE: (employeeId) => `/EmployeeResignation/employee/${employeeId}`,
        APPROVAL: "/EmployeeResignation/approval",
        PENDING_MANAGER: "/EmployeeResignation/pending-manager",
        MANAGER_APPROVAL: "/EmployeeResignation/manager-approval",
        PENDING_HR: "/EmployeeResignation/pending-hr",
        HR_APPROVAL: "/EmployeeResignation/hr-approval",
    },

    EMPLOYEE_SHIFT: {
        ASSIGN: "/EmployeeShift/assign",
        BULK_ASSIGN: "/EmployeeShift/bulk-assign",
        LIST: "/EmployeeShift",
        BY_EMPLOYEE: (employeeId) => `/EmployeeShift/${employeeId}`,
        DELETE: (assignmentId) => `/EmployeeShift/${assignmentId}`,
        UNASSIGN: (employeeId) => `/EmployeeShift/employee/${employeeId}/unassign`,
    },

    EMPLOYEE_WEEKLY_OFF: {
        LIST: "/EmployeeWeeklyOff",
        CREATE: "/EmployeeWeeklyOff",
        BY_ID: (id) => `/EmployeeWeeklyOff/${id}`,
        UPDATE: (id) => `/EmployeeWeeklyOff/${id}`,
        DELETE: (id) => `/EmployeeWeeklyOff/${id}`,
    },

    EXIT_INTERVIEW: {
        CREATE: "/ExitInterview",
        LIST: "/ExitInterview",
        BY_RESIGNATION: (resignationId) => `/ExitInterview/resignation/${resignationId}`,
        DELETE: (exitInterviewId) => `/ExitInterview/${exitInterviewId}`,
    },

    FULL_FINAL_SETTLEMENT: {
        GENERATE: "/FullFinalSettlement/generate",
        APPROVE: "/FullFinalSettlement/approve",
        LIST: "/FullFinalSettlement",
        BY_EMPLOYEE: (employeeId) => `/FullFinalSettlement/${employeeId}`,
        DELETE: (settlementId) => `/FullFinalSettlement/${settlementId}`,
        PDF: (settlementId) => `/FullFinalSettlement/${settlementId}/pdf`,
    },

    GOAL_REVIEW: {
        LIST: "/GoalReview",
        CREATE: "/GoalReview",
        UPDATE: (id) => `/GoalReview/${id}`,
        DELETE: (id) => `/GoalReview/${id}`,
    },

    PERFORMANCE_CYCLE: {
        LIST: "/PerformanceCycle",
        CREATE: "/PerformanceCycle",
        BY_ID: (id) => `/PerformanceCycle/${id}`,
        UPDATE: (id) => `/PerformanceCycle/${id}`,
        DELETE: (id) => `/PerformanceCycle/${id}`,
        DASHBOARD: "/PerformanceDashboard",
    },

    SHIFT: {
        LIST: "/Shift",
        CREATE: "/Shift",
        BY_ID: (id) => `/Shift/${id}`,
        UPDATE: (id) => `/Shift/${id}`,
        DELETE: (id) => `/Shift/${id}`,
    },

    SHIFT_CHANGE_REQUEST: {
        LIST: "/ShiftChangeRequest",
        CREATE: "/ShiftChangeRequest",
        BY_ID: (id) => `/ShiftChangeRequest/${id}`,
        DELETE: (id) => `/ShiftChangeRequest/${id}`,
        APPROVE: "/ShiftChangeRequest/approve",
        APPROVE_BY_ID: (id) => `/ShiftChangeRequest/${id}/approve`,
        REJECT: (id) => `/ShiftChangeRequest/${id}/reject`,
    },

    SHIFT_PLANNER: {
        LIST: "/ShiftPlanner",
        CREATE: "/ShiftPlanner",
        BY_ID: (id) => `/ShiftPlanner/${id}`,
        UPDATE: (id) => `/ShiftPlanner/${id}`,
        DELETE: (id) => `/ShiftPlanner/${id}`,
        PUBLISH: (id) => `/ShiftPlanner/publish/${id}`,
        COPY_WEEK: "/ShiftPlanner/copy-week",
        COPY_MONTH: "/ShiftPlanner/copy-month",
    },

    SHIFT_ROTATION: {
        LIST: "/ShiftRotation",
        CREATE: "/ShiftRotation",
        BY_ID: (id) => `/ShiftRotation/${id}`,
        UPDATE: (id) => `/ShiftRotation/${id}`,
        DELETE: (id) => `/ShiftRotation/${id}`,
    },

    SHIFT_SWAP: {
        LIST: "/ShiftSwap",
        CREATE: "/ShiftSwap",
        BY_ID: (id) => `/ShiftSwap/${id}`,
        DELETE: (id) => `/ShiftSwap/${id}`,
        EMPLOYEE_ACCEPT: (id) => `/ShiftSwap/${id}/employee-accept`,
        EMPLOYEE_REJECT: (id) => `/ShiftSwap/${id}/employee-reject`,
        ADMIN_APPROVE: (id) => `/ShiftSwap/${id}/admin-approve`,
        ADMIN_REJECT: (id) => `/ShiftSwap/${id}/admin-reject`,
    },

    SHIFT_ROSTER: {
        LIST: "/ShiftRoster",
        CREATE: "/ShiftRoster",
        BY_ID: (id) => `/ShiftRoster/${id}`,
        UPDATE: (id) => `/ShiftRoster/${id}`,
        DELETE: (id) => `/ShiftRoster/${id}`,
        BY_EMPLOYEE: (employeeId) => `/ShiftRoster/employee/${employeeId}`,
        BULK: "/ShiftRoster/bulk",
    },

    // ================= TAXATION =================
    TAX_DECLARATION: {
        LIST: "/TaxDeclaration",
        CREATE: "/TaxDeclaration",
        UPDATE: "/TaxDeclaration",
        BY_EMPLOYEE: (employeeId) => `/TaxDeclaration/${employeeId}`,
        SUBMIT: (id) => `/TaxDeclaration/submit/${id}`,
        APPROVE: (id) => `/TaxDeclaration/approve/${id}`,
        DELETE: (id) => `/TaxDeclaration/${id}`,
    },

    TAX_DECLARATION_ITEM: {
        CREATE: "/TaxDeclarationItem",
        UPDATE: "/TaxDeclarationItem",
        BY_DECLARATION: (declarationId) => `/TaxDeclarationItem/${declarationId}`,
        DELETE: (id) => `/TaxDeclarationItem/${id}`,
    },

    TAX_PROOF: {
        UPLOAD: "/TaxProof/upload",
        BY_ITEM: (itemId) => `/TaxProof/${itemId}`,
        APPROVE: (id) => `/TaxProof/approve/${id}`,
        REJECT: (id) => `/TaxProof/reject/${id}`,
        DELETE: (id) => `/TaxProof/${id}`,
    },

    TDS: {
        CALCULATE: (employeeId) => `/TDS/calculate/${employeeId}`,
        BY_EMPLOYEE: (employeeId) => `/TDS/${employeeId}`,
    },

    TEMPLATE: {
        LIST: "/Template",
        CREATE: "/Template",
        DELETE: (id) => `/Template/${id}`,
        DOWNLOAD: (id) => `/Template/download/${id}`,
        SET_DEFAULT: (id) => `/Template/set-default/${id}`,
    },

    TEMPLATE_MODULE: {
        LIST: "/TemplateModule",
        CREATE: "/TemplateModule",
        UPDATE: (id) => `/TemplateModule/${id}`,
        DELETE: (id) => `/TemplateModule/${id}`,
    },

    WORKFLOW: {
        CREATE: "/Workflow/create",
        ADD_STEP: "/Workflow/add-step",
        LIST: "/Workflow",
        STEPS: (workflowId) => `/Workflow/${workflowId}/steps`,
        PENDING: (approverId) => `/Workflow/pending/${approverId}`,
        HISTORY: "/Workflow/history",
        APPROVE: "/Workflow/approve",
    },

    FORM16: {
        GENERATE: (employeeId) => `/Form16/generate/${employeeId}`,
        BY_EMPLOYEE: (employeeId) => `/Form16/${employeeId}`,
        DOWNLOAD: (id) => `/Form16/download/${id}`,
        DELETE: (id) => `/Form16/${id}`,
    },

    TEAM: {
        LIST: "/Team",
        CREATE: "/Team/create",
        EXPORT: "/Team/export",
        GET_BY_ID: (teamId) => `/Team/${teamId}`,
        UPDATE: "/Team/update",
        DELETE: (teamId) => `/Team/${teamId}`,
        ADD_MEMBERS: "/Team/add-members",
        REMOVE_MEMBER: (teamId, employeeId) =>
            `/Team/${teamId}/member/${employeeId}`,
        UPDATE_REPORTING_DAYS: "/Team/update-reporting-days",
        UPLOAD_REPORTING_DAYS: "/Team/upload-reporting-days",
        UPLOAD_TEAM_REPORTING_DAYS: "/Team/upload-team-reporting-days",
        DOWNLOAD_REPORTING_DAYS_TEMPLATE: "/Team/download-reporting-days-template",
        DOWNLOAD_TEAM_REPORTING_DAYS_TEMPLATE: "/Team/download-team-reporting-days-template",
        UPDATE_WEEKLY_OFF: "/Team/update-weekly-off",
        MEMBER_OVERRIDE: "/Team/member-override",
        AVAILABLE_EMPLOYEES: "/Team/available-employees",
        AVAILABLEEMPLOYEES: "/Team/available-employees",
        MANAGERS: "/Team/managers",
        PROJECT_TEAMS: "/Team/project-teams",
        MY_TEAM: "/Team/my-team",
        // Keep the nested alias pointing at the Team-specific project selector contract.
        projects: {
            list: "/Team/project-teams",
        },
    },

    // ================= HOLIDAYS =================
    HOLIDAYS: {
        LIST: "/Holidays",
        CREATE: "/Holidays",
        UPDATE: (id) => `/Holidays/${id}`,
        DELETE: (id) => `/Holidays/${id}`,
    },

    // ================= JOB OPENINGS =================
    JOBS: {
        LIST: "/JobOpenings",
        CREATE: "/JobOpenings",
        UPDATE: (title) => `/JobOpenings/${title}`,
        DELETE: (title) => `/JobOpenings/${title}`,
    },

    // ================= PROJECTS =================
    PROJECTS: {
        LIST: "/Projects",
        CREATE: "/Projects",
        GET_BY_ID: (id) => `/Projects/${id}`,
        UPDATE: (id) => `/Projects/${id}`,
        DELETE: (id) => `/Projects/${id}`,
    },

    // ================= TICKETS =================
    TICKETS: {
        LIST: "/Ticket/GetAll",
        CREATE: "/Ticket/Create",
        GET_BY_ID: (id) => `/Ticket/${id}`,
        BY_EMPLOYEE: (employeeId) => `/Ticket/employee/${employeeId}`,
        UPDATE: (id) => `/Ticket/Update/${id}`,
        DELETE: (id) => `/Ticket/${id}`,
        UPDATE_STATUS: (id) => `/Ticket/UpdateStatus/${id}`,
        MY_TICKETS: "/Ticket/MyTickets",
        PENDING_TICKETS: "/Ticket/pending",
        START_WORK: "/Ticket/start-work",
        STOP_WORK: "/Ticket/stop-work",
        AUTO_ASSIGN: "/Ticket/auto-assign",
        EXPORT: "/Ticket/Export",
        EXPORT_PROJECT: (projectId) =>
            `/Ticket/Export/Project/${encodeURIComponent(String(projectId))}`,
        DOWNLOAD_TEMPLATE: "/Ticket/DownloadTemplate",
        BULK_UPLOAD: "/Ticket/BulkUpload",
    },

    // ================= ROLES =================
    ROLES: {
        LIST: "/Roles",
        CREATE: "/Roles",
        UPDATE: (id) => `/Roles/${id}`,
        DELETE: (id) => `/Roles/${id}`,
    },

    // ================= ROLE PERMISSION =================
    ROLE_PERMISSION: {
        GET: (roleName) => `/RolePermission/${encodePathSegment(roleName)}`,
        SAVE: "/RolePermission/save",
        MODULES: "/RolePermission/allowed-modules",
        EMPLOYEES: (roleName) => `/RolePermission/employees/${encodePathSegment(roleName)}`,
    },

    // ================= USER PERMISSION =================
    USER_PERMISSION: {
        SAVE: "/UserPermission",
        GET: (employeeId) => `/UserPermission/${employeeId}`,
        ALLOWED: (employeeId) => `/UserPermission/allowed/${employeeId}`,
    },

    // ================= PERMISSION =================
    PERMISSION: {
        GET: "/Permission",
    },

    // ================= REPORTS =================
    REPORTS: {
        ALL: "/reports/all",
    },

    // ================= AUDIT LOGS =================
    AUDIT_LOGS: {
        LIST: "/AuditLogs",
        SUMMARY: "/AuditLogs/summary",
        BY_ID: (id) => `/AuditLogs/${encodePathSegment(id)}`,
        EXPORT: "/AuditLogs/export",
    },

    // ================= PAYSLIP =================
    PAYSLIP: {
        // Kept as PaySlip because that is what the current app/backend uses.
        GENERATE: "/PaySlip/generate",
        GENERATE_ALL: "/PaySlip/generate-all",
        SEND_ALL_EMAILS: "/PaySlip/send-all-emails",
        RECENT: "/PaySlip/recent",
        PREVIEW: (id) => `/PaySlip/preview/${id}`,
        DOWNLOAD: (id) => `/PaySlip/download/${id}`,
        DELETE: (id) => `/PaySlip/${id}`,
        SALARY_REGISTER: "/PaySlip/salary-register",
        MY: "/PaySlip/my",
        MANUAL_GENERATE: "/manual-payslip/generate",
    },

    // ================= OFFER LETTER =================
    OFFER: {
        // Kept Generate casing to match the current working backend route.
        GENERATE: "/OfferLetter/Generate",
        LIST: "/OfferLetter/all",
        CALCULATE_BREAKUP: (ctc) =>
            `/OfferLetter/salary-structure/${encodeURIComponent(String(ctc))}`,
        PREVIEW: (id) => `/OfferLetter/preview/${id}`,
        SEND: "/OfferLetter/send",
        SEND_STATUS: (id) => `/OfferLetter/${id}/send-status`,
        DOWNLOAD: (id) => `/OfferLetter/download/${id}`,
        DELETE: (id) => `/OfferLetter/${id}`,
    },

    // ================= RELIEVING LETTER =================
    RELIEVING_LETTER: {
        GENERATE: "/RelievingLetter/generate",
        GET_ALL: "/RelievingLetter/all",
        PREVIEW: (id) => `/RelievingLetter/preview/${id}`,
        SEND: "/RelievingLetter/send",
        SEND_STATUS: (id) => `/RelievingLetter/${id}/send-status`,
        DOWNLOAD: (id) => `/RelievingLetter/download/${id}`,
        DELETE: (id) => `/RelievingLetter/${id}`,
    },

    // ================= EXPERIENCE LETTER =================
    EXPERIENCE_LETTER: {
        GENERATE: "/ExperienceOfferLetter/generate",
        LIST: "/ExperienceOfferLetter/all",
        DOWNLOAD: (id) => `/ExperienceOfferLetter/download/${id}`,
    },

    // ================= TENANT FEATURE PERMISSIONS =================
    SUPER_ADMIN_PERMISSIONS: {
        BY_ORG: (orgCode) => `/SuperAdminPermissions/${encodePathSegment(orgCode)}`,
        TOGGLE: (orgCode) => `/SuperAdminPermissions/${encodePathSegment(orgCode)}/toggle`,
        TENANT_MODULES: "/SuperAdminPermissions/tenant-modules",
    },

    // ================= SEARCH =================
    SEARCH: {
        MODULE: "/ModuleSearch/search",
    },

    // ================= LEAVE BALANCE =================
    LEAVE_BALANCE: {
        GET: (id) => `/LeaveBalance/${id}`,
        BALANCE: (employeeId) => `/LeaveBalance/balance/${employeeId}`,
        MY_LEAVE_BALANCE: "/LeaveBalance/my-leave-balance",
    },

    // ================= LOGISTICS =================
    // Canonical single-source-of-truth endpoint registry for every Logistics Suite module
    // (Settings, Masters, Fleet, Drivers, Compliance, Bookings, Consignments & Documents).
    LOGISTICS: {
        SETTINGS: {
            GET: `${LOGISTICS_BASE}/settings`,
            UPDATE: `${LOGISTICS_BASE}/settings`,
        },
        NUMBER_SEQUENCES: {
            LIST: `${LOGISTICS_BASE}/number-sequences`,
            CREATE: `${LOGISTICS_BASE}/number-sequences`,
            UPDATE: (id) => `${LOGISTICS_BASE}/number-sequences/${encodePathSegment(id)}`,
            PREVIEW: (key) => `${LOGISTICS_BASE}/number-sequences/${encodePathSegment(key)}/preview`,
        },
        MASTERS: {
            VEHICLE_TYPES: {
                LIST: `${LOGISTICS_BASE}/masters/vehicle-types`,
                CREATE: `${LOGISTICS_BASE}/masters/vehicle-types`,
                UPDATE: (id) => `${LOGISTICS_BASE}/masters/vehicle-types/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/masters/vehicle-types/${encodePathSegment(id)}`,
            },
            MATERIAL_CATEGORIES: {
                LIST: `${LOGISTICS_BASE}/masters/material-categories`,
                CREATE: `${LOGISTICS_BASE}/masters/material-categories`,
                UPDATE: (id) => `${LOGISTICS_BASE}/masters/material-categories/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/masters/material-categories/${encodePathSegment(id)}`,
            },
            CUSTOMERS: {
                LIST: `${LOGISTICS_BASE}/masters/customers`,
                BY_ID: (id) => `${LOGISTICS_BASE}/masters/customers/${encodePathSegment(id)}`,
                CREATE: `${LOGISTICS_BASE}/masters/customers`,
                UPDATE: (id) => `${LOGISTICS_BASE}/masters/customers/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/masters/customers/${encodePathSegment(id)}`,
                ADDRESSES: (customerId) => `${LOGISTICS_BASE}/masters/customers/${encodePathSegment(customerId)}/addresses`,
                UPDATE_ADDRESS: (customerId, addressId) =>
                    `${LOGISTICS_BASE}/masters/customers/${encodePathSegment(customerId)}/addresses/${encodePathSegment(addressId)}`,
                DELETE_ADDRESS: (customerId, addressId) =>
                    `${LOGISTICS_BASE}/masters/customers/${encodePathSegment(customerId)}/addresses/${encodePathSegment(addressId)}`,
            },
            BRANCHES: `${LOGISTICS_BASE}/masters/branches`,
            LOCATIONS: {
                LIST: `${LOGISTICS_BASE}/masters/locations`,
                BY_ID: (id) => `${LOGISTICS_BASE}/masters/locations/${encodePathSegment(id)}`,
                CREATE: `${LOGISTICS_BASE}/masters/locations`,
                UPDATE: (id) => `${LOGISTICS_BASE}/masters/locations/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/masters/locations/${encodePathSegment(id)}`,
                CHECK_GEOFENCE: (id) => `${LOGISTICS_BASE}/masters/locations/${encodePathSegment(id)}/check-geofence`,
            },
            ROUTES: {
                LIST: `${LOGISTICS_BASE}/masters/routes`,
                BY_ID: (id) => `${LOGISTICS_BASE}/masters/routes/${encodePathSegment(id)}`,
                CREATE: `${LOGISTICS_BASE}/masters/routes`,
                UPDATE: (id) => `${LOGISTICS_BASE}/masters/routes/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/masters/routes/${encodePathSegment(id)}`,
            },
            RATE_CARDS: {
                LIST: `${LOGISTICS_BASE}/masters/rate-cards`,
                BY_ID: (id) => `${LOGISTICS_BASE}/masters/rate-cards/${encodePathSegment(id)}`,
                CREATE: `${LOGISTICS_BASE}/masters/rate-cards`,
                UPDATE: (id) => `${LOGISTICS_BASE}/masters/rate-cards/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/masters/rate-cards/${encodePathSegment(id)}`,
                CALCULATE_QUOTE: `${LOGISTICS_BASE}/masters/rate-cards/calculate-quote`,
            },
            TAX_CHARGES: {
                LIST: `${LOGISTICS_BASE}/masters/tax-charges`,
                CREATE: `${LOGISTICS_BASE}/masters/tax-charges`,
                UPDATE: (id) => `${LOGISTICS_BASE}/masters/tax-charges/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/masters/tax-charges/${encodePathSegment(id)}`,
            },
            RATE_OVERRIDE_AUDITS: {
                LIST: `${LOGISTICS_BASE}/masters/rate-override-audits`,
                CREATE: `${LOGISTICS_BASE}/masters/rate-override-audits`,
            },
        },
        FLEET: {
            VEHICLES: {
                LIST: `${LOGISTICS_BASE}/fleet/vehicles`,
                BY_ID: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(id)}`,
                CREATE: `${LOGISTICS_BASE}/fleet/vehicles`,
                UPDATE: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(id)}`,
                STATUS: (id) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(id)}/status`,
            },
            DOCUMENTS: {
                LIST: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(vehicleId)}/documents`,
                CREATE: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(vehicleId)}/documents`,
                VERIFY: (docId) => `${LOGISTICS_BASE}/fleet/documents/${encodePathSegment(docId)}/verify`,
                DOWNLOAD: (docId) => `${LOGISTICS_BASE}/fleet/documents/${encodePathSegment(docId)}/download`,
                DELETE: (docId) => `${LOGISTICS_BASE}/fleet/documents/${encodePathSegment(docId)}`,
            },
            MAINTENANCE: {
                LIST: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(vehicleId)}/maintenance`,
                ALL: `${LOGISTICS_BASE}/fleet/maintenance`,
                CREATE: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(vehicleId)}/maintenance`,
                COMPLETE: (id) => `${LOGISTICS_BASE}/fleet/maintenance/${encodePathSegment(id)}/complete`,
            },
            FUEL_LOGS: {
                LIST: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(vehicleId)}/fuel-logs`,
                CREATE: (vehicleId) => `${LOGISTICS_BASE}/fleet/vehicles/${encodePathSegment(vehicleId)}/fuel-logs`,
                DELETE: (id) => `${LOGISTICS_BASE}/fleet/fuel-logs/${encodePathSegment(id)}`,
            },
        },
        DRIVERS: {
            ELIGIBLE_EMPLOYEES: `${LOGISTICS_BASE}/drivers/eligible-employees`,
            LIST: `${LOGISTICS_BASE}/drivers`,
            BY_ID: (id) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(id)}`,
            CREATE: `${LOGISTICS_BASE}/drivers`,
            UPDATE: (id) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(id)}`,
            DELETE: (id) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(id)}`,
            LICENCES: {
                LIST: (driverId) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(driverId)}/licences`,
                CREATE: (driverId) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(driverId)}/licences`,
                VERIFY: (licenceId) => `${LOGISTICS_BASE}/drivers/licences/${encodePathSegment(licenceId)}/verify`,
                DELETE: (licenceId) => `${LOGISTICS_BASE}/drivers/licences/${encodePathSegment(licenceId)}`,
            },
            ASSIGNMENTS: {
                LIST: (driverId) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(driverId)}/assignments`,
                CREATE: (driverId) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(driverId)}/assignments`,
                RELEASE: (assignmentId) => `${LOGISTICS_BASE}/drivers/assignments/${encodePathSegment(assignmentId)}/end`,
            },
            DUTY_LOGS: {
                LIST: (driverId) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(driverId)}/duty-logs`,
                START: (driverId) => `${LOGISTICS_BASE}/drivers/${encodePathSegment(driverId)}/duty-logs/start`,
                END: (dutyLogId) => `${LOGISTICS_BASE}/drivers/duty-logs/${encodePathSegment(dutyLogId)}/end`,
            },
        },
        COMPLIANCE: {
            TEMPLATES: {
                LIST: `${LOGISTICS_BASE}/compliance/inspection-templates`,
                CREATE: `${LOGISTICS_BASE}/compliance/inspection-templates`,
                UPDATE: (id) => `${LOGISTICS_BASE}/compliance/inspection-templates/${encodePathSegment(id)}`,
                DELETE: (id) => `${LOGISTICS_BASE}/compliance/inspection-templates/${encodePathSegment(id)}`,
            },
            INSPECTIONS: {
                LIST: `${LOGISTICS_BASE}/compliance/inspections`,
                CREATE: `${LOGISTICS_BASE}/compliance/inspections`,
                CLEAR_BLOCK: (id) => `${LOGISTICS_BASE}/compliance/inspections/${encodePathSegment(id)}/signoff`,
            },
            INCIDENTS: {
                LIST: `${LOGISTICS_BASE}/compliance/incidents`,
                CREATE: `${LOGISTICS_BASE}/compliance/incidents`,
                UPDATE: (id) => `${LOGISTICS_BASE}/compliance/incidents/${encodePathSegment(id)}`,
                CLOSE: (id) => `${LOGISTICS_BASE}/compliance/incidents/${encodePathSegment(id)}/close`,
            },
            CLAIMS: {
                LIST: `${LOGISTICS_BASE}/compliance/insurance-claims`,
                CREATE: `${LOGISTICS_BASE}/compliance/insurance-claims`,
                UPDATE: (id) => `${LOGISTICS_BASE}/compliance/insurance-claims/${encodePathSegment(id)}`,
                APPROVE: (id) => `${LOGISTICS_BASE}/compliance/insurance-claims/${encodePathSegment(id)}/approve`,
            },
            VIOLATIONS: {
                LIST: `${LOGISTICS_BASE}/compliance/safety-violations`,
                CREATE: `${LOGISTICS_BASE}/compliance/safety-violations`,
                UPDATE: (id) => `${LOGISTICS_BASE}/compliance/safety-violations/${encodePathSegment(id)}`,
                CLOSE: (id) => `${LOGISTICS_BASE}/compliance/safety-violations/${encodePathSegment(id)}/close`,
            },
            EXPIRY_ALERTS: {
                LIST: `${LOGISTICS_BASE}/compliance/expiry-alerts`,
                SCAN: `${LOGISTICS_BASE}/compliance/expiry-alerts/scan`,
                ACKNOWLEDGE: (id) => `${LOGISTICS_BASE}/compliance/expiry-alerts/${encodePathSegment(id)}/resolve`,
            },
        },
        ELIGIBILITY: {
            CHECK: `${LOGISTICS_BASE}/eligibility/check`,
        },
        /** Warehouse structure, item catalog, and goods receipt note APIs. */
        WAREHOUSES: {
            LIST: `${LOGISTICS_BASE}/warehouses`,
            CREATE: `${LOGISTICS_BASE}/warehouses`,
            STATUS: (warehouseId) => `${LOGISTICS_BASE}/warehouses/${encodePathSegment(warehouseId)}/status`,
            ZONES: (warehouseId) => `${LOGISTICS_BASE}/warehouses/${encodePathSegment(warehouseId)}/zones`,
            RACKS: (zoneId) => `${LOGISTICS_BASE}/warehouses/zones/${encodePathSegment(zoneId)}/racks`,
            BINS: (rackId) => `${LOGISTICS_BASE}/warehouses/racks/${encodePathSegment(rackId)}/bins`,
            ITEMS: `${LOGISTICS_BASE}/warehouses/items`,
            GRNS: `${LOGISTICS_BASE}/warehouses/grns`,
            GRN_BY_ID: (grnId) => `${LOGISTICS_BASE}/warehouses/grns/${encodePathSegment(grnId)}`,
            CREATE_GRN: `${LOGISTICS_BASE}/warehouses/grns`,
            UPDATE_GRN: (grnId) => `${LOGISTICS_BASE}/warehouses/grns/${encodePathSegment(grnId)}`,
            POST_GRN: (grnId) => `${LOGISTICS_BASE}/warehouses/grns/${encodePathSegment(grnId)}/post`,
            REVERSE_GRN: (grnId) => `${LOGISTICS_BASE}/warehouses/grns/${encodePathSegment(grnId)}/reverse`,
        },
        /**
         * LogisticsBookings APIs (/api/logistics/bookings/*)
         * Covers paginated booking listing, creation, detail lookup, update,
         * cancellation, multipart CSV / JSON bulk import, and batch history.
         */
        BOOKINGS: {
            /** GET /api/logistics/bookings?page=1&pageSize=20&search=&status= — paginated bookings list */
            LIST: `${LOGISTICS_BASE}/bookings`,
            /** POST /api/logistics/bookings — create booking with RateCard pricing (201 Created) */
            CREATE: `${LOGISTICS_BASE}/bookings`,
            /** GET /api/logistics/bookings/{id} — single booking details with line items */
            BY_ID: (id) => `${LOGISTICS_BASE}/bookings/${encodePathSegment(id)}`,
            /** PUT /api/logistics/bookings/{id} — update booking route, vehicleType, notes, and items */
            UPDATE: (id) => `${LOGISTICS_BASE}/bookings/${encodePathSegment(id)}`,
            /** POST /api/logistics/bookings/{id}/cancel — cancel an active booking (204 No Content) */
            CANCEL: (id) => `${LOGISTICS_BASE}/bookings/${encodePathSegment(id)}/cancel`,
            /** POST /api/logistics/bookings/bulk-import — multipart/form-data upload (clientBatchId, file) */
            BULK_IMPORT: `${LOGISTICS_BASE}/bookings/bulk-import`,
            /** POST /api/logistics/bookings/bulk-import/json — JSON batch import (clientBatchId, originalFileName, rows) */
            BULK_IMPORT_JSON: `${LOGISTICS_BASE}/bookings/bulk-import/json`,
            /** GET /api/logistics/bookings/bulk-import/batches?page=1&pageSize=20 — bulk import history batches */
            BULK_IMPORT_BATCHES: `${LOGISTICS_BASE}/bookings/bulk-import/batches`,
            /** GET /api/logistics/bookings/bulk-import/batches/{batchId} — single bulk import batch status & rowErrors */
            BULK_IMPORT_BATCH_BY_ID: (batchId) =>
                `${LOGISTICS_BASE}/bookings/bulk-import/batches/${encodePathSegment(batchId)}`,
            /** DELETE /api/logistics/bookings/{id} — delete draft/cancelled booking */
            DELETE: (id) => `${LOGISTICS_BASE}/bookings/${encodePathSegment(id)}`,
            /** PATCH /api/logistics/bookings/{id}/status — transition workflow status */
            STATUS: (id) => `${LOGISTICS_BASE}/bookings/${encodePathSegment(id)}/status`,
            /** POST /api/logistics/bookings/calculate-freight — live RateCard quote preview */
            CALCULATE_FREIGHT: `${LOGISTICS_BASE}/bookings/calculate-freight`,
            /** POST /api/logistics/bookings/import/validate — validate CSV import rows */
            IMPORT_VALIDATE: `${LOGISTICS_BASE}/bookings/import/validate`,
            /** POST /api/logistics/bookings/import — legacy CSV commit fallback */
            IMPORT_CSV: `${LOGISTICS_BASE}/bookings/import`,
            /** GET /api/logistics/bookings/export — export bookings CSV */
            EXPORT_CSV: `${LOGISTICS_BASE}/bookings/export`,
        },
        /** Logistics Consignments & Lorry Receipt (LR) APIs */
        CONSIGNMENTS: {
            /** GET /api/logistics/consignments?page=1&pageSize=20&search=&status= — paginated consignments */
            LIST: `${LOGISTICS_BASE}/consignments`,
            /** POST /api/logistics/consignments — generate a consignment / LR from { bookingId } */
            CREATE: `${LOGISTICS_BASE}/consignments`,
            /** GET /api/logistics/consignments/{id} — single consignment detail by ID */
            BY_ID: (id) => `${LOGISTICS_BASE}/consignments/${encodePathSegment(id)}`,
            /** GET /api/logistics/consignments/{id}/lr-pdf — binary application/pdf LR stream */
            LR_PDF: (id) => `${LOGISTICS_BASE}/consignments/${encodePathSegment(id)}/lr-pdf`,
        },
        /** Logistics Document Repository PDF Streaming APIs */
        DOCUMENTS: {
            /** GET /api/logistics/documents/lr/{consignmentId} — binary application/pdf Lorry Receipt document */
            LR_PDF: (consignmentId) => `${LOGISTICS_BASE}/documents/lr/${encodePathSegment(consignmentId)}`,
            /** GET /api/logistics/documents/trip-sheet/{tripId} — binary application/pdf Trip Sheet document */
            TRIP_SHEET_PDF: (tripId) => `${LOGISTICS_BASE}/documents/trip-sheet/${encodePathSegment(tripId)}`,
        },
        /**
         * LogisticsTrips APIs (/api/logistics/trips/*)
         * Covers trip listing, creation, detail lookup, vehicle/driver assignment,
         * consignment attachment, and trip cancellation.
         */
        TRIPS: {
            /** GET /api/logistics/trips?page=1&pageSize=20&search=&status= — paginated trips list */
            LIST: `${LOGISTICS_BASE}/trips`,
            /** POST /api/logistics/trips — create a new planned trip (201 Created) */
            CREATE: `${LOGISTICS_BASE}/trips`,
            /** GET /api/logistics/trips/{id} — single trip details with stops, consignments & statusHistory */
            BY_ID: (id) => `${LOGISTICS_BASE}/trips/${encodePathSegment(id)}`,
            /** POST /api/logistics/trips/{id}/assign — assign { vehicleId, driverProfileId } to trip */
            ASSIGN: (id) => `${LOGISTICS_BASE}/trips/${encodePathSegment(id)}/assign`,
            /** POST /api/logistics/trips/{id}/consignments — attach { consignmentIds } to trip */
            CONSIGNMENTS: (id) => `${LOGISTICS_BASE}/trips/${encodePathSegment(id)}/consignments`,
            /** POST /api/logistics/trips/{id}/cancel — cancel trip with { reason } */
            CANCEL: (id) => `${LOGISTICS_BASE}/trips/${encodePathSegment(id)}/cancel`,
        },
        /**
         * LogisticsDriverMobile APIs (/api/logistics/driver-mobile/*)
         * Covers driver trips, pre-trip inspection, trip start, stop arrival & pickup,
         * GPS pings/batch, POD OTP issue/verify, POD submission, and idempotent offline sync.
         */
        DRIVER_MOBILE: {
            /** GET /api/logistics/driver-mobile/trips — driver self-service or admin view */
            MY_TRIPS: `${LOGISTICS_BASE}/driver-mobile/trips`,
            /** GET /api/logistics/driver-mobile/trips?page=1&pageSize=20&status= — paginated driver trips */
            TRIPS: `${LOGISTICS_BASE}/driver-mobile/trips`,
            /** GET /api/logistics/driver-mobile/trips/{tripId} — single trip with stops & inspections */
            TRIP_BY_ID: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/pre-trip-inspection — submit vehicle checklist */
            PRE_TRIP_INSPECTION: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/pre-trip-inspection`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/start — transition trip to InTransit */
            START_TRIP: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/start`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/stops/{stopId}/arrive — mark stop arrival */
            STOP_ARRIVE: (tripId, stopId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/stops/${encodePathSegment(stopId)}/arrive`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/stops/{stopId}/confirm-pickup — confirm pickup */
            STOP_CONFIRM_PICKUP: (tripId, stopId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/stops/${encodePathSegment(stopId)}/confirm-pickup`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/gps — record single GPS ping */
            GPS: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/gps`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/gps/batch — record batched GPS points */
            GPS_BATCH: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/gps/batch`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/pod/otp/issue — issue recipient OTP challenge */
            POD_OTP_ISSUE: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/pod/otp/issue`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/pod/otp/verify — verify recipient OTP challenge */
            POD_OTP_VERIFY: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/pod/otp/verify`,
            /** POST /api/logistics/driver-mobile/trips/{tripId}/pod — submit delivery proof */
            POD: (tripId) =>
                `${LOGISTICS_BASE}/driver-mobile/trips/${encodePathSegment(tripId)}/pod`,
            /** POST /api/logistics/driver-mobile/offline-sync — idempotent offline operations sync */
            OFFLINE_SYNC: `${LOGISTICS_BASE}/driver-mobile/offline-sync`,
        },
        /** Tenant-scoped admin/dispatcher views; protected by Driver Mobile App View permission. */
        DRIVER_APP_ADMIN: {
            ACTIVITY: `${LOGISTICS_BASE}/driver-app/activity`,
            PODS: `${LOGISTICS_BASE}/driver-app/pod`,
            OFFLINE_QUEUE: `${LOGISTICS_BASE}/driver-app/offline-queue`,
            EXCEPTIONS: `${LOGISTICS_BASE}/pod/exceptions`,
        },
        /**
         * LogisticsTracking APIs (/api/logistics/tracking/*)
         * Covers live trip tracking status with stale-GPS threshold evaluation,
         * chronological GPS trail points, trip geofence Enter/Exit events,
         * and organization geofence management (GET/POST).
         */
        TRACKING: {
            /**
             * GET /api/logistics/tracking/trips/{tripId}?staleThresholdMinutes=15
             * Returns latest telemetry coordinates, speed, recorded timestamp, and Active/Stale status.
             */
            TRIP_STATUS: (tripId) =>
                `${LOGISTICS_BASE}/tracking/trips/${encodePathSegment(tripId)}`,
            /**
             * GET /api/logistics/tracking/trips/{tripId}/trail?limit=200
             * Returns historical GPS breadcrumbs ordered for trail replay.
             */
            TRIP_TRAIL: (tripId) =>
                `${LOGISTICS_BASE}/tracking/trips/${encodePathSegment(tripId)}/trail`,
            /**
             * GET /api/logistics/tracking/trips/{tripId}/geofence-events
             * Returns Enter/Exit geofence checkpoint events for a specific trip.
             */
            TRIP_GEOFENCE_EVENTS: (tripId) =>
                `${LOGISTICS_BASE}/tracking/trips/${encodePathSegment(tripId)}/geofence-events`,
            /**
             * GET  /api/logistics/tracking/geofences — list active geofence zones
             * POST /api/logistics/tracking/geofences — create geofence { locationId, name, centerLatitude, centerLongitude, radiusMeters }
             */
            GEOFENCES: `${LOGISTICS_BASE}/tracking/geofences`,
        },
        /**
         * LogisticsPod & Exceptions APIs (/api/logistics/pod/*)
         * Covers Proof-of-Delivery inspection, multipart photo/signature media upload & download,
         * transit exception listing/creation, and EMS ticket adapter retry integration.
         */
        POD: {
            /**
             * GET /api/logistics/pod/{podId}
             * Returns ProofOfDeliveryDto including items, media, OTP verification, and signature flags.
             */
            BY_ID: (podId) =>
                `${LOGISTICS_BASE}/pod/${encodePathSegment(podId)}`,
            /**
             * POST /api/logistics/pod/{podId}/media?mediaType=photo
             * Uploads multipart/form-data proof media (photo/signature) and returns SHA-256 metadata.
             */
            MEDIA_UPLOAD: (podId) =>
                `${LOGISTICS_BASE}/pod/${encodePathSegment(podId)}/media`,
            /**
             * GET /api/logistics/pod/{podId}/media/{mediaId}
             * Streams stored POD media binary attachment with content-disposition filename.
             */
            MEDIA_BY_ID: (podId, mediaId) =>
                `${LOGISTICS_BASE}/pod/${encodePathSegment(podId)}/media/${encodePathSegment(mediaId)}`,
            /**
             * GET  /api/logistics/pod/exceptions?tripId=&consignmentId= — list POD/transit exceptions
             * POST /api/logistics/pod/exceptions — report exception { clientOperationId, tripId, consignmentId, exceptionType, severity, description, createEmsTicket }
             */
            EXCEPTIONS: `${LOGISTICS_BASE}/pod/exceptions`,
            /**
             * POST /api/logistics/pod/exceptions/{exceptionId}/retry-ticket
             * Retries creating/linking an EMS ticket via the configured ticket adapter.
             */
            RETRY_EXCEPTION_TICKET: (exceptionId) =>
                `${LOGISTICS_BASE}/pod/exceptions/${encodePathSegment(exceptionId)}/retry-ticket`,
        },
        /** Legacy Logistics endpoints retained by the billing and settlements modules. */
        LEGACY_DASHBOARD: {
            SUMMARY: "/LogisticsDashboard",
            RECENT_TRIPS: "/LogisticsDashboard/trips/recent",
            ACTIVE_DISPATCHES: "/LogisticsDashboard/dispatches/active",
            FLEET_AVAILABILITY: "/LogisticsDashboard/fleet/availability",
            DRIVER_AVAILABILITY: "/LogisticsDashboard/drivers/availability",
            PENDING_DELIVERIES: "/LogisticsDashboard/deliveries/pending",
            BRANCH_PERFORMANCE: "/LogisticsDashboard/branches/performance",
            ALERTS: "/LogisticsDashboard/alerts",
            RECENT_ACTIVITIES: "/LogisticsDashboard/activities/recent",
            EXPORT: (reportType) => `/LogisticsDashboard/exports/${encodePathSegment(reportType)}`,
            DOWNLOAD: (reportType) => `/LogisticsDashboard/downloads/${encodePathSegment(reportType)}`,
        },
        BILLING: {
            DASHBOARD: {
                SUMMARY: "/LogisticsBilling/dashboard",
                MONTHLY_TREND: "/LogisticsBilling/dashboard/monthly-trend",
                PAYMENT_STATUS: "/LogisticsBilling/dashboard/payment-status",
                CUSTOMER_SUMMARY: "/LogisticsBilling/dashboard/customer-summary",
                TRANSPORTER_SUMMARY: "/LogisticsBilling/dashboard/transporter-summary",
                AGEING_SUMMARY: "/LogisticsBilling/dashboard/ageing-summary",
            },
            INVOICES: {
                LIST: "/LogisticsBilling/invoices",
                DETAIL: (id) => `/LogisticsBilling/invoices/${encodePathSegment(id)}`,
                CREATE: "/LogisticsBilling/invoices",
                UPDATE: (id) => `/LogisticsBilling/invoices/${encodePathSegment(id)}`,
                DELETE: (id) => `/LogisticsBilling/invoices/${encodePathSegment(id)}`,
                ACTION: (id, action) => `/LogisticsBilling/invoices/${encodePathSegment(id)}/${encodePathSegment(action)}`,
                HISTORY: (id) => `/LogisticsBilling/invoices/${encodePathSegment(id)}/history`,
                PDF: (id) => `/LogisticsBilling/invoices/${encodePathSegment(id)}/pdf`,
                EXPORT: "/LogisticsBilling/invoices/export",
                ITEMS: (id) => `/LogisticsBilling/invoices/${encodePathSegment(id)}/items`,
                ITEM: (id, itemId) => `/LogisticsBilling/invoices/${encodePathSegment(id)}/items/${encodePathSegment(itemId)}`,
            },
            CUSTOMER_PAYMENTS: {
                LIST: "/LogisticsBilling/customer-payments",
                DETAIL: (id) => `/LogisticsBilling/customer-payments/${encodePathSegment(id)}`,
                CREATE: "/LogisticsBilling/customer-payments",
                UPDATE: (id) => `/LogisticsBilling/customer-payments/${encodePathSegment(id)}`,
                ALLOCATE: (id) => `/LogisticsBilling/customer-payments/${encodePathSegment(id)}/allocate`,
                ALLOCATIONS: (id) => `/LogisticsBilling/customer-payments/${encodePathSegment(id)}/allocations`,
                REVERSE: (id) => `/LogisticsBilling/customer-payments/${encodePathSegment(id)}/reverse`,
                RECEIPT: (id) => `/LogisticsBilling/customer-payments/${encodePathSegment(id)}/receipt`,
                EXPORT: "/LogisticsBilling/customer-payments/export",
            },
            TRANSPORTER_BILLS: {
                LIST: "/LogisticsBilling/transporter-bills",
                DETAIL: (id) => `/LogisticsBilling/transporter-bills/${encodePathSegment(id)}`,
                CREATE: "/LogisticsBilling/transporter-bills",
                UPDATE: (id) => `/LogisticsBilling/transporter-bills/${encodePathSegment(id)}`,
                DELETE: (id) => `/LogisticsBilling/transporter-bills/${encodePathSegment(id)}`,
                ACTION: (id, action) => `/LogisticsBilling/transporter-bills/${encodePathSegment(id)}/${encodePathSegment(action)}`,
                HISTORY: (id) => `/LogisticsBilling/transporter-bills/${encodePathSegment(id)}/history`,
                PDF: (id) => `/LogisticsBilling/transporter-bills/${encodePathSegment(id)}/pdf`,
                EXPORT: "/LogisticsBilling/transporter-bills/export",
            },
            TRANSPORTER_PAYMENTS: {
                LIST: "/LogisticsBilling/transporter-payments",
                DETAIL: (id) => `/LogisticsBilling/transporter-payments/${encodePathSegment(id)}`,
                CREATE: "/LogisticsBilling/transporter-payments",
                ALLOCATE: (id) => `/LogisticsBilling/transporter-payments/${encodePathSegment(id)}/allocate`,
                REVERSE: (id) => `/LogisticsBilling/transporter-payments/${encodePathSegment(id)}/reverse`,
                VOUCHER: (id) => `/LogisticsBilling/transporter-payments/${encodePathSegment(id)}/voucher`,
                EXPORT: "/LogisticsBilling/transporter-payments/export",
            },
            NOTES: {
                CREDIT_LIST: "/LogisticsBilling/credit-notes",
                CREDIT_CREATE: "/LogisticsBilling/credit-notes",
                CREDIT_DETAIL: (id) => `/LogisticsBilling/credit-notes/${encodePathSegment(id)}`,
                CREDIT_ACTION: (id, action) => `/LogisticsBilling/credit-notes/${encodePathSegment(id)}/${encodePathSegment(action)}`,
                CREDIT_PDF: (id) => `/LogisticsBilling/credit-notes/${encodePathSegment(id)}/pdf`,
                DEBIT_LIST: "/LogisticsBilling/debit-notes",
                DEBIT_CREATE: "/LogisticsBilling/debit-notes",
                DEBIT_DETAIL: (id) => `/LogisticsBilling/debit-notes/${encodePathSegment(id)}`,
                DEBIT_ACTION: (id, action) => `/LogisticsBilling/debit-notes/${encodePathSegment(id)}/${encodePathSegment(action)}`,
                DEBIT_PDF: (id) => `/LogisticsBilling/debit-notes/${encodePathSegment(id)}/pdf`,
            },
            RECEIVABLES: {
                LIST: "/LogisticsBilling/receivables",
                CUSTOMERS: "/LogisticsBilling/receivables/customers",
                AGEING: "/LogisticsBilling/receivables/ageing",
                AGEING_DETAILS: "/LogisticsBilling/receivables/ageing/details",
                OVERDUE: "/LogisticsBilling/receivables/overdue",
                CUSTOMER_STATEMENT: (id) => `/LogisticsBilling/receivables/customer-statement/${encodePathSegment(id)}`,
            },
            PAYABLES: {
                LIST: "/LogisticsBilling/payables",
                TRANSPORTERS: "/LogisticsBilling/payables/transporters",
                AGEING: "/LogisticsBilling/payables/ageing",
                OVERDUE: "/LogisticsBilling/payables/overdue",
                TRANSPORTER_STATEMENT: (id) => `/LogisticsBilling/payables/transporter-statement/${encodePathSegment(id)}`,
            },
            TAX: {
                SUMMARY: "/LogisticsBilling/tax/summary",
                MONTHLY: "/LogisticsBilling/tax/monthly",
                CUSTOMER_WISE: "/LogisticsBilling/tax/customer-wise",
                INVOICE_WISE: "/LogisticsBilling/tax/invoice-wise",
                EXPORT: "/LogisticsBilling/tax/export",
            },
            REPORTS: {
                CUSTOMER_WISE: "/LogisticsBilling/reports/customer-wise",
                MONTHLY: "/LogisticsBilling/reports/monthly",
                INVOICE_REGISTER: "/LogisticsBilling/reports/invoice-register",
                COLLECTION: "/LogisticsBilling/reports/collection",
                OUTSTANDING: "/LogisticsBilling/reports/outstanding",
                OVERDUE: "/LogisticsBilling/reports/overdue",
                TRANSPORTER_BILLS: "/LogisticsBilling/reports/transporter-bills",
                TRANSPORTER_PAYMENTS: "/LogisticsBilling/reports/transporter-payments",
                GST: "/LogisticsBilling/reports/gst",
                CREDIT_DEBIT_NOTES: "/LogisticsBilling/reports/credit-debit-notes",
                SHIPMENT_REVENUE: "/LogisticsBilling/reports/shipment-revenue",
                TRIP_REVENUE: "/LogisticsBilling/reports/trip-revenue",
            },
        },
        EXPENSES_SETTLEMENTS: {
            DASHBOARD: {
                SUMMARY: "/LogisticsExpensesSettlements/dashboard",
                EXPENSES: "/LogisticsExpensesSettlements/dashboard/expense-summary",
                ADVANCES: "/LogisticsExpensesSettlements/dashboard/advance-summary",
                SETTLEMENTS: "/LogisticsExpensesSettlements/dashboard/settlement-summary",
                PENDING_APPROVALS: "/LogisticsExpensesSettlements/dashboard/pending-approvals",
                DRIVER_BALANCES: "/LogisticsExpensesSettlements/dashboard/driver-balances",
                RECENT_EXPENSES: "/LogisticsExpensesSettlements/dashboard/recent-expenses",
                RECENT_SETTLEMENTS: "/LogisticsExpensesSettlements/dashboard/recent-settlements",
            },
            CATEGORIES: {
                LIST: "/LogisticsExpensesSettlements/categories",
                CREATE: "/LogisticsExpensesSettlements/categories",
                DETAIL: (id) => `/LogisticsExpensesSettlements/categories/${encodePathSegment(id)}`,
                UPDATE: (id) => `/LogisticsExpensesSettlements/categories/${encodePathSegment(id)}`,
                DELETE: (id) => `/LogisticsExpensesSettlements/categories/${encodePathSegment(id)}`,
                STATUS: (id) => `/LogisticsExpensesSettlements/categories/${encodePathSegment(id)}/status`,
            },
            EXPENSES: {
                LIST: "/LogisticsExpensesSettlements/expenses", CREATE: "/LogisticsExpensesSettlements/expenses",
                DETAIL: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}`,
                UPDATE: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}`,
                DELETE: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}`,
                BY_TRIP: (id) => `/LogisticsExpensesSettlements/expenses/trip/${encodePathSegment(id)}`,
                BY_DRIVER: (id) => `/LogisticsExpensesSettlements/expenses/driver/${encodePathSegment(id)}`,
                BY_VEHICLE: (id) => `/LogisticsExpensesSettlements/expenses/vehicle/${encodePathSegment(id)}`,
                BY_BRANCH: (id) => `/LogisticsExpensesSettlements/expenses/branch/${encodePathSegment(id)}`,
                SUBMIT: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}/submit`,
                APPROVE: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}/approve`,
                REJECT: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}/reject`,
                HISTORY: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}/history`,
                STATISTICS: "/LogisticsExpensesSettlements/expenses/statistics",
                ATTACHMENTS: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}/attachments`,
                RECEIPT: (id) => `/LogisticsExpensesSettlements/expenses/${encodePathSegment(id)}/receipt`,
            },
            ADVANCES: {
                LIST: "/LogisticsExpensesSettlements/advances", CREATE: "/LogisticsExpensesSettlements/advances",
                DETAIL: (id) => `/LogisticsExpensesSettlements/advances/${encodePathSegment(id)}`,
                UPDATE: (id) => `/LogisticsExpensesSettlements/advances/${encodePathSegment(id)}`,
                BY_DRIVER: (id) => `/LogisticsExpensesSettlements/advances/driver/${encodePathSegment(id)}`,
                BY_TRIP: (id) => `/LogisticsExpensesSettlements/advances/trip/${encodePathSegment(id)}`,
                APPROVE: (id) => `/LogisticsExpensesSettlements/advances/${encodePathSegment(id)}/approve`,
                REJECT: (id) => `/LogisticsExpensesSettlements/advances/${encodePathSegment(id)}/reject`,
                ISSUE: (id) => `/LogisticsExpensesSettlements/advances/${encodePathSegment(id)}/issue`,
                DRIVER_BALANCE: (id) => `/LogisticsExpensesSettlements/advances/driver/${encodePathSegment(id)}/balance`,
                DRIVER_HISTORY: (id) => `/LogisticsExpensesSettlements/advances/driver/${encodePathSegment(id)}/history`,
            },
            ADJUSTMENTS: {
                LIST: "/LogisticsExpensesSettlements/adjustments", CREATE: "/LogisticsExpensesSettlements/adjustments",
                REVERSE: (id) => `/LogisticsExpensesSettlements/adjustments/${encodePathSegment(id)}/reverse`,
            },
            SETTLEMENTS: {
                LIST: "/LogisticsExpensesSettlements/settlements",
                DETAIL: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}`,
                UPDATE: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}`,
                BY_DRIVER: (id) => `/LogisticsExpensesSettlements/settlements/driver/${encodePathSegment(id)}`,
                BY_TRIP: (id) => `/LogisticsExpensesSettlements/settlements/trip/${encodePathSegment(id)}`,
                PREVIEW: "/LogisticsExpensesSettlements/settlements/preview", GENERATE: "/LogisticsExpensesSettlements/settlements/generate",
                BREAKDOWN: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/breakdown`,
                SUBMIT: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/submit`,
                APPROVE: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/approve`,
                REJECT: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/reject`,
                CLOSE: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/close`,
                HISTORY: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/history`,
                DETAILS: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/details`,
                STATEMENT: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/statement`,
                STATEMENT_PDF: (id) => `/LogisticsExpensesSettlements/settlements/${encodePathSegment(id)}/statement/pdf`,
            },
            PAYMENTS: {
                LIST: "/LogisticsExpensesSettlements/settlement-payments",
                DETAIL: (id) => `/LogisticsExpensesSettlements/settlement-payments/${encodePathSegment(id)}`,
                BY_SETTLEMENT: (id) => `/LogisticsExpensesSettlements/settlement-payments/settlement/${encodePathSegment(id)}`,
                BY_DRIVER: (id) => `/LogisticsExpensesSettlements/settlement-payments/driver/${encodePathSegment(id)}`,
                PAY_DRIVER: "/LogisticsExpensesSettlements/settlement-payments/pay-driver",
                RECOVER_DRIVER: "/LogisticsExpensesSettlements/settlement-payments/recover-driver",
                REVERSE: (id) => `/LogisticsExpensesSettlements/settlement-payments/${encodePathSegment(id)}/reverse`,
                HISTORY: "/LogisticsExpensesSettlements/settlement-payments/history",
                OUTSTANDING: "/LogisticsExpensesSettlements/settlement-payments/outstanding-balances",
            },
            REPORTS: {
                TRIP_EXPENSES: "/LogisticsExpensesSettlements/reports/trip-expenses",
                DRIVER_EXPENSES: "/LogisticsExpensesSettlements/reports/driver-expenses",
                CATEGORIES: "/LogisticsExpensesSettlements/reports/categories",
                PENDING_APPROVALS: "/LogisticsExpensesSettlements/reports/pending-approvals",
                DRIVER_ADVANCES: "/LogisticsExpensesSettlements/reports/driver-advances",
                ADVANCE_UTILIZATION: "/LogisticsExpensesSettlements/reports/advance-utilization",
                SETTLEMENTS: "/LogisticsExpensesSettlements/reports/settlements",
                DRIVER_PAYABLE: "/LogisticsExpensesSettlements/reports/driver-payable",
                DRIVER_RECOVERABLE: "/LogisticsExpensesSettlements/reports/driver-recoverable",
                SETTLEMENT_PAYMENTS: "/LogisticsExpensesSettlements/reports/settlement-payments",
                BRANCH_EXPENSES: "/LogisticsExpensesSettlements/reports/branch-expenses",
                MONTHLY_EXPENSES: "/LogisticsExpensesSettlements/reports/monthly-expenses",
                EXPORT: (key) => `/LogisticsExpensesSettlements/reports/${encodePathSegment(key)}/export`,
            },
        },
    },
};

export const API_ENDPOINTS = {
    public: {
        landingLogo: API.PUBLIC.LANDING_LOGO,
    },
    auth: {
        superAdminLogin: API.AUTH.SUPER_ADMIN_LOGIN,
        adminLogin: API.AUTH.ADMIN_LOGIN,
        userLogin: API.AUTH.USER_LOGIN,
        userRegister: API.AUTH.REGISTER,
        adminForgotPassword: API.AUTH.ADMIN.FORGOT_PASSWORD,
        adminVerifyOtp: API.AUTH.ADMIN.VERIFY_OTP,
        adminResetPassword: API.AUTH.ADMIN.RESET_PASSWORD,
        adminChangePassword: API.AUTH.ADMIN.CHANGE_PASSWORD,
        userForgotPassword: API.AUTH.USER.FORGOT_PASSWORD,
        userVerifyOtp: API.AUTH.USER.VERIFY_OTP,
        userResetPassword: API.AUTH.USER.RESET_PASSWORD,
        employeeChangePassword: API.AUTH.EMPLOYEES.CHANGE_PASSWORD,
        // Backward-compatible aliases used by current screens.
        forgotPassword: API.AUTH.ADMIN.FORGOT_PASSWORD,
        verifyOtp: API.AUTH.ADMIN.VERIFY_OTP,
        resetPassword: API.AUTH.ADMIN.RESET_PASSWORD,
        forgotPasswordByRole: (role = "admin") =>
            String(role).toLowerCase() === "user"
                ? API.AUTH.USER.FORGOT_PASSWORD
                : API.AUTH.ADMIN.FORGOT_PASSWORD,
        verifyOtpByRole: (role = "admin") =>
            String(role).toLowerCase() === "user"
                ? API.AUTH.USER.VERIFY_OTP
                : API.AUTH.ADMIN.VERIFY_OTP,
        resetPasswordByRole: (role = "admin") =>
            String(role).toLowerCase() === "user"
                ? API.AUTH.USER.RESET_PASSWORD
                : API.AUTH.ADMIN.RESET_PASSWORD,
        changePasswordByRole: (role = "admin") =>
            isAdminChangePasswordRole(role)
                ? API.AUTH.ADMIN.CHANGE_PASSWORD
                : API.AUTH.EMPLOYEES.CHANGE_PASSWORD,
    },
    USER: {
        FORGOT_PASSWORD: API.AUTH.USER.FORGOT_PASSWORD,
        VERIFY_OTP: API.AUTH.USER.VERIFY_OTP,
        RESET_PASSWORD: API.AUTH.USER.RESET_PASSWORD,
    },
    rolePermission: {
        allowedModules: API.ROLE_PERMISSION.MODULES,
        get: API.ROLE_PERMISSION.GET,
        byRoleId: API.ROLE_PERMISSION.GET,
        byRoleName: API.ROLE_PERMISSION.GET,
        save: API.ROLE_PERMISSION.SAVE,
        employees: API.ROLE_PERMISSION.EMPLOYEES,
    },
    userPermission: {
        save: API.USER_PERMISSION.SAVE,
        get: API.USER_PERMISSION.GET,
        allowed: API.USER_PERMISSION.ALLOWED,
    },
    permission: {
        get: API.PERMISSION.GET,
    },
    dashboard: API.DASHBOARD.ADMIN,
    // superAdmin: {
    //   login: API.SUPER_ADMIN.LOGIN,
    //   dashboard: API.SUPER_ADMIN.DASHBOARD,
    // },
    // adminManagement: {
    //   create: API.ADMIN.CREATE,
    //   list: API.ADMIN.LIST,
    //   updateStatus: API.ADMIN.UPDATE_STATUS,
    // },
    // adminPermission: {
    //   save: API.ADMIN_PERMISSION.SAVE,
    //   get: API.ADMIN_PERMISSION.GET,
    //   allowedModules: API.ADMIN_PERMISSION.ALLOWED_MODULES,
    // },
    // adminSubscription: {
    //   create: API.ADMIN_SUBSCRIPTION.CREATE,
    //   list: API.ADMIN_SUBSCRIPTION.LIST,
    //   byAdmin: API.ADMIN_SUBSCRIPTION.GET_BY_ADMIN,
    //   update: API.ADMIN_SUBSCRIPTION.UPDATE,
    //   usage: API.ADMIN_SUBSCRIPTION.USAGE,
    // },
    superAdmin: {
        login: API.SUPER_ADMIN.LOGIN,
        dashboard: API.SUPER_ADMIN.DASHBOARD,
        enhancedDashboard: API.SUPER_ADMIN.ENHANCED_DASHBOARD,
        admins: API.SUPER_ADMIN.ADMINS,
        adminById: API.SUPER_ADMIN.ADMIN_BY_ID,
        assignAdminOrganization: API.SUPER_ADMIN.ASSIGN_ADMIN_ORGANIZATION,
        auditLogsPermission: API.SUPER_ADMIN.AUDIT_LOGS_PERMISSION,
        updateAdminStatus: API.SUPER_ADMIN.UPDATE_ADMIN_STATUS,
        roles: API.SUPER_ADMIN.ROLES,
        roleById: API.SUPER_ADMIN.ROLE_BY_ID,
        updateRoleStatus: API.SUPER_ADMIN.UPDATE_ROLE_STATUS,
        roleUsers: API.SUPER_ADMIN.ROLE_USERS,
        settings: API.SUPER_ADMIN.SETTINGS,
        landingLogo: API.SUPER_ADMIN.LANDING_LOGO,
        landingContactEmail: API.SUPER_ADMIN.LANDING_CONTACT_EMAIL,
        brandingLogo: API.SUPER_ADMIN.BRANDING_LOGO,
        search: API.SUPER_ADMIN.SEARCH,
        superAdmin: API.SUPER_ADMIN.NOTIFICATIONS,
        superAdminUnreadCount: API.SUPER_ADMIN.NOTIFICATIONS_UNREAD_COUNT,
        superAdminRead: API.SUPER_ADMIN.NOTIFICATION_READ,
        superAdminReadAll: API.SUPER_ADMIN.NOTIFICATIONS_READ_ALL,
    },
    adminManagement: {
        create: API.ADMIN.CREATE,
        list: API.ADMIN.LIST,
        updateStatus: API.ADMIN.UPDATE_STATUS,
    },
    organizations: {
        list: API.SUPER_ADMIN.ORGANIZATIONS.LIST,
        create: API.SUPER_ADMIN.ORGANIZATIONS.CREATE,
        byId: API.SUPER_ADMIN.ORGANIZATIONS.BY_ID,
        assignableAdmins: API.SUPER_ADMIN.ORGANIZATIONS.ASSIGNABLE_ADMINS,
        updateStatus: API.SUPER_ADMIN.ORGANIZATIONS.UPDATE_STATUS,
        subscription: API.SUPER_ADMIN.ORGANIZATIONS.SUBSCRIPTION,
        subscriptionUsage: API.SUPER_ADMIN.ORGANIZATIONS.SUBSCRIPTION_USAGE,
        subscriptions: API.SUPER_ADMIN.ORGANIZATIONS.SUBSCRIPTIONS,
        employees: API.SUPER_ADMIN.ORGANIZATIONS.EMPLOYEES,
        employeeById: API.SUPER_ADMIN.ORGANIZATIONS.EMPLOYEE_BY_ID,
        updateEmployeeStatus: API.SUPER_ADMIN.ORGANIZATIONS.UPDATE_EMPLOYEE_STATUS,
    },
    adminPermission: {
        save: API.ADMIN_PERMISSION.SAVE,
        get: API.ADMIN_PERMISSION.GET,
        auditLogs: API.ADMIN_PERMISSION.AUDIT_LOGS,
        auditLogsStatus: API.ADMIN_PERMISSION.AUDIT_LOGS_STATUS,
        allowedModules: API.ADMIN_PERMISSION.ALLOWED_MODULES,
        catalog: API.ADMIN_PERMISSION.CATALOG,
    },
    auditLogs: {
        list: API.AUDIT_LOGS.LIST,
        summary: API.AUDIT_LOGS.SUMMARY,
        byId: API.AUDIT_LOGS.BY_ID,
        export: API.AUDIT_LOGS.EXPORT,
    },
    adminSubscription: {
        create: API.ADMIN_SUBSCRIPTION.CREATE,
        list: API.ADMIN_SUBSCRIPTION.LIST,
        byAdmin: API.ADMIN_SUBSCRIPTION.GET_BY_ADMIN,
        update: API.ADMIN_SUBSCRIPTION.UPDATE,
        usage: API.ADMIN_SUBSCRIPTION.USAGE,
    },

    userDashboard: API.DASHBOARD.USER,
    departments: {
        list: API.DEPARTMENTS.LIST,
        roots: API.DEPARTMENTS.ROOTS,
        children: API.DEPARTMENTS.CHILDREN,
        grouped: API.DEPARTMENTS.GROUPED,
        tree: API.DEPARTMENTS.TREE,
        byId: API.DEPARTMENTS.GET_BY_ID,
    },
    employees: {
        list: API.EMPLOYEES.LIST,
        byId: API.EMPLOYEES.UPDATE,
        downloadFullMaster: API.EMPLOYEES.DOWNLOAD_FULL_MASTER,
        downloadEmployeeTemplate: API.EMPLOYEES.DOWNLOAD_EMPLOYEE_TEMPLATE,
        bulkUpload: API.EMPLOYEES.BULK_UPLOAD,
        upcomingBirthdays: API.EMPLOYEES.UPCOMING_BIRTHDAYS,
        rolesByDepartment: API.EMPLOYEES.ROLES_BY_DEPARTMENT,
        exportProfilePdf: API.EMPLOYEES.EXPORT_PROFILE_PDF,
    },
    employeeFullDetail: {
        byId: API.EMPLOYEE_FULL.GET_BY_ID,
        myDetails: API.EMPLOYEE_FULL.MY_DETAILS,
    },
    employeePersonalInfo: {
        list: API.EMPLOYEE_PERSONAL.LIST,
        byEmployeeId: API.EMPLOYEE_PERSONAL.GET_BY_ID,
    },
    employeeBankDetails: {
        list: API.BANK.LIST,
        byEmployeeId: API.BANK.UPDATE,
    },
    employeeSalaryStructure: {
        list: API.EMPLOYEE_SALARY_STRUCTURE.CREATE,
        byEmployeeId: API.EMPLOYEE_SALARY_STRUCTURE.GET_BY_EMPLOYEE,
        update: API.EMPLOYEE_SALARY_STRUCTURE.UPDATE,
    },
    employeeEducation: {
        list: API.EDUCATION.CREATE,
        byEmployeeId: API.EDUCATION.GET_BY_ID,
    },
    employeeExperience: {
        list: API.EXPERIENCE.CREATE,
        byEmployeeId: API.EXPERIENCE.UPDATE,
    },
    employeeDocuments: {
        upload: API.EMPLOYEE_DOCUMENTS.UPLOAD,
        byEmployeeId: API.EMPLOYEE_DOCUMENTS.GET_BY_EMPLOYEE,
        download: API.EMPLOYEE_DOCUMENTS.DOWNLOAD,
        view: API.EMPLOYEE_DOCUMENTS.VIEW,
        delete: API.EMPLOYEE_DOCUMENTS.DELETE,
        verify: API.EMPLOYEE_DOCUMENTS.VERIFY,
        reject: API.EMPLOYEE_DOCUMENTS.REJECT,
        checklist: API.EMPLOYEE_DOCUMENTS.CHECKLIST,
    },
    onboardingPersonalInfo: {
        list: API.ONBOARDING_PERSONAL_INFO.LIST,
        create: API.ONBOARDING_PERSONAL_INFO.CREATE,
        byOnboardingId: API.ONBOARDING_PERSONAL_INFO.GET_BY_ID,
        update: API.ONBOARDING_PERSONAL_INFO.UPDATE,
        delete: API.ONBOARDING_PERSONAL_INFO.DELETE,
    },
    onboardingEducation: {
        list: API.ONBOARDING_EDUCATION.LIST,
        create: API.ONBOARDING_EDUCATION.CREATE,
        byOnboardingId: API.ONBOARDING_EDUCATION.GET_BY_ID,
        update: API.ONBOARDING_EDUCATION.UPDATE,
    },
    onboardingExperience: {
        list: API.ONBOARDING_EXPERIENCE.LIST,
        create: API.ONBOARDING_EXPERIENCE.CREATE,
        byOnboardingId: API.ONBOARDING_EXPERIENCE.GET_BY_ID,
        update: API.ONBOARDING_EXPERIENCE.UPDATE,
    },
    onboardingDocuments: {
        upload: API.ONBOARDING_DOCUMENTS.UPLOAD,
        byOnboardingId: API.ONBOARDING_DOCUMENTS.GET_BY_ONBOARDING,
        byId: API.ONBOARDING_DOCUMENTS.GET_BY_ID,
        download: API.ONBOARDING_DOCUMENTS.DOWNLOAD,
        delete: API.ONBOARDING_DOCUMENTS.DELETE,
    },
    agreements: {
        upload: API.AGREEMENTS.UPLOAD,
        sign: API.AGREEMENTS.SIGN,

        getAll: API.AGREEMENTS.ADMIN_STATUS,

        myAgreements: API.AGREEMENTS.MY_AGREEMENTS,
        preview: API.AGREEMENTS.PREVIEW,

        pending: API.AGREEMENTS.PENDING,
        signed: API.AGREEMENTS.SIGNED,

        viewAgreement: API.AGREEMENTS.VIEW_AGREEMENT,
        viewSigned: API.AGREEMENTS.VIEW_SIGNED,
        downloadSigned: API.AGREEMENTS.DOWNLOAD_SIGNED,

        download: API.AGREEMENTS.DOWNLOAD,
        filePath: API.AGREEMENTS.FILE_PATH,
    },
    company: {
        // 🔥 ADD THIS (MAIN COMPANY APIs)
        create: "/Company",
        getById: (id) => `/Company/${id}`,
        update: (id) => `/Company/${id}`,

        // EXISTING
        branches: {
            list: API.BRANCHES.LIST,
            byId: API.BRANCHES.UPDATE,
        },
        holidays: {
            list: API.HOLIDAYS.LIST,
            byId: API.HOLIDAYS.UPDATE,
        },
        projects: {
            list: API.PROJECTS.LIST,
            byId: API.PROJECTS.UPDATE,
        },
    },

    masters: {
        roles: {
            list: API.ROLES.LIST,
            byId: API.ROLES.UPDATE,
        },
        clients: {
            list: API.CLIENTS.LIST,
            byId: API.CLIENTS.UPDATE,
        },
        assets: {
            list: API.ASSETS.LIST,
            byId: API.ASSETS.UPDATE,
        },
    },
    attendance: {
        checkIn: API.ATTENDANCE.CHECKIN,
        checkOut: API.ATTENDANCE.CHECKOUT,

        startBreak: API.ATTENDANCE.START_BREAK,
        endBreak: API.ATTENDANCE.END_BREAK,
        weekly: API.ATTENDANCE.WEEKLY,
        previousWeek: API.ATTENDANCE.PREVIOUS_WEEK,
        previousMonth: API.ATTENDANCE.PREVIOUS_MONTH,
        today: API.ATTENDANCE.TODAY,
        monthly: API.ATTENDANCE.MONTHLY,
        adminUpdate: API.ATTENDANCE.UPDATE,
        dashboardAttendance: API.ATTENDANCE.USER_DASHBOARD_OVERVIEW,
        userDashboardOverview: API.ATTENDANCE.USER_DASHBOARD_OVERVIEW,
        adminDashboardOverview: API.ATTENDANCE.ADMIN_DASHBOARD_OVERVIEW,
        month: API.ATTENDANCE.MONTH,
        currentMonth: API.ATTENDANCE.CURRENT_MONTH,
        downloadMonthly: API.ATTENDANCE.DOWNLOAD_MONTHLY,
        downloadWeekly: API.ATTENDANCE.DOWNLOAD_WEEKLY,
        downloadDaily: API.ATTENDANCE.DOWNLOAD_DAILY,
        uploadMonthly: API.ATTENDANCE.UPLOAD_MONTHLY,

        workingHours: API.ATTENDANCE.WORKING_HOURS,
    },
    faceRecognition: {
        status: API.FACE_RECOGNITION.STATUS,
        createSession: API.FACE_RECOGNITION.CREATE_SESSION,
        completeLiveness: API.FACE_RECOGNITION.COMPLETE_LIVENESS,
        register: API.FACE_RECOGNITION.REGISTER,
        verify: API.FACE_RECOGNITION.VERIFY,
        history: API.FACE_RECOGNITION.HISTORY,
        reRegister: API.FACE_RECOGNITION.RE_REGISTER,
        revoke: API.FACE_RECOGNITION.REVOKE,
        adminProfiles: API.FACE_RECOGNITION.ADMIN_PROFILES,
        adminLogs: API.FACE_RECOGNITION.ADMIN_LOGS,
        adminAlternativeAttendance: API.FACE_RECOGNITION.ADMIN_ALTERNATIVE_ATTENDANCE,
    },
    leave: {
        list: API.LEAVE.LIST,
        all: API.LEAVE.ALL,
        balance: API.LEAVE.BALANCE,
        byId: API.LEAVE.DELETE,
        updateStatus: API.LEAVE.APPROVE,
        revoke: API.LEAVE.REVOKE,
        employeeLeaveDetails: API.LEAVE.employeeLeaveDetails,
        cancel: (id) => `/EmployeeLeave/cancel/${id}`,
    },
    wfh: {
        apply: API.WFH.APPLY,
        all: API.WFH.ALL,
        my: API.WFH.MY,
        myWfh: API.WFH.MY,
        updateStatus: API.WFH.UPDATE_STATUS,
        revoke: API.WFH.REVOKE,
        cancel: API.WFH.CANCEL,
    },
    settings: {
        email: API.SETTINGS.EMAIL,
        emailSenders: API.SETTINGS.EMAIL_SENDERS,
        emailSender: API.SETTINGS.EMAIL_SENDER,
        emailPurposeMappings: API.SETTINGS.EMAIL_PURPOSE_MAPPINGS,
        attendance: API.SETTINGS.ATTENDANCE,
        leave: API.SETTINGS.LEAVE,
        wfh: API.SETTINGS.WFH,
        notificationEmployees: API.SETTINGS.NOTIFICATION_EMPLOYEES,
        company: API.SETTINGS.COMPANY,
        notification: API.SETTINGS.NOTIFICATION,
        general: API.SETTINGS.GENERAL,
        policies: API.SETTINGS.POLICIES,
        policy: API.SETTINGS.POLICY,
        updatePolicy: API.SETTINGS.UPDATE_POLICY,
        branding: API.SETTINGS.BRANDING,
        brandingUpload: API.SETTINGS.BRANDING_UPLOAD,
    },
    appraisal: {
        list: API.APPRAISAL.LIST,
        create: API.APPRAISAL.CREATE,
        byEmployee: API.APPRAISAL.BY_EMPLOYEE,
        managerReview: API.APPRAISAL.MANAGER_REVIEW,
        hrReview: API.APPRAISAL.HR_REVIEW,
        delete: API.APPRAISAL.DELETE,
    },
    appraisalSalary: {
        byAppraisal: API.APPRAISAL_SALARY.BY_APPRAISAL,
        save: API.APPRAISAL_SALARY.SAVE,
        generateLetter: API.APPRAISAL_SALARY.GENERATE_LETTER,
        download: API.APPRAISAL_SALARY.DOWNLOAD,
        sendEmail: API.APPRAISAL_SALARY.SEND_EMAIL,
    },
    employeeClearance: {
        create: API.EMPLOYEE_CLEARANCE.CREATE,
        department: API.EMPLOYEE_CLEARANCE.DEPARTMENT,
        byResignation: API.EMPLOYEE_CLEARANCE.BY_RESIGNATION,
        pending: API.EMPLOYEE_CLEARANCE.PENDING,
        completed: API.EMPLOYEE_CLEARANCE.COMPLETED,
    },
    employeeGoal: {
        list: API.EMPLOYEE_GOAL.LIST,
        create: API.EMPLOYEE_GOAL.CREATE,
        byEmployee: API.EMPLOYEE_GOAL.BY_EMPLOYEE,
        update: API.EMPLOYEE_GOAL.UPDATE,
        delete: API.EMPLOYEE_GOAL.DELETE,
    },
    employeeResignation: {
        employeeResignation: API.EMPLOYEE_RESIGNATION.EMPLOYEE_RESIGNATION,
        apply: API.EMPLOYEE_RESIGNATION.APPLY,
        update: API.EMPLOYEE_RESIGNATION.UPDATE,
        delete: API.EMPLOYEE_RESIGNATION.DELETE,
        byId: API.EMPLOYEE_RESIGNATION.BY_ID,
        list: API.EMPLOYEE_RESIGNATION.LIST,
        byEmployee: API.EMPLOYEE_RESIGNATION.BY_EMPLOYEE,
        approval: API.EMPLOYEE_RESIGNATION.APPROVAL,
        pendingManager: API.EMPLOYEE_RESIGNATION.PENDING_MANAGER,
        managerApproval: API.EMPLOYEE_RESIGNATION.MANAGER_APPROVAL,
        pendingHr: API.EMPLOYEE_RESIGNATION.PENDING_HR,
        hrApproval: API.EMPLOYEE_RESIGNATION.HR_APPROVAL,
    },
    employeeShift: {
        assign: API.EMPLOYEE_SHIFT.ASSIGN,
        bulkAssign: API.EMPLOYEE_SHIFT.BULK_ASSIGN,
        list: API.EMPLOYEE_SHIFT.LIST,
        byEmployee: API.EMPLOYEE_SHIFT.BY_EMPLOYEE,
        delete: API.EMPLOYEE_SHIFT.DELETE,
        unassign: API.EMPLOYEE_SHIFT.UNASSIGN,
    },
    employeeWeeklyOff: {
        list: API.EMPLOYEE_WEEKLY_OFF.LIST,
        create: API.EMPLOYEE_WEEKLY_OFF.CREATE,
        byId: API.EMPLOYEE_WEEKLY_OFF.BY_ID,
        update: API.EMPLOYEE_WEEKLY_OFF.UPDATE,
        delete: API.EMPLOYEE_WEEKLY_OFF.DELETE,
    },
    exitInterview: {
        create: API.EXIT_INTERVIEW.CREATE,
        list: API.EXIT_INTERVIEW.LIST,
        byResignation: API.EXIT_INTERVIEW.BY_RESIGNATION,
        delete: API.EXIT_INTERVIEW.DELETE,
    },
    fullFinalSettlement: {
        generate: API.FULL_FINAL_SETTLEMENT.GENERATE,
        approve: API.FULL_FINAL_SETTLEMENT.APPROVE,
        list: API.FULL_FINAL_SETTLEMENT.LIST,
        byEmployee: API.FULL_FINAL_SETTLEMENT.BY_EMPLOYEE,
        delete: API.FULL_FINAL_SETTLEMENT.DELETE,
        pdf: API.FULL_FINAL_SETTLEMENT.PDF,
    },
    goalReview: {
        list: API.GOAL_REVIEW.LIST,
        create: API.GOAL_REVIEW.CREATE,
        update: API.GOAL_REVIEW.UPDATE,
        delete: API.GOAL_REVIEW.DELETE,
    },
    performanceCycle: {
        list: API.PERFORMANCE_CYCLE.LIST,
        create: API.PERFORMANCE_CYCLE.CREATE,
        byId: API.PERFORMANCE_CYCLE.BY_ID,
        update: API.PERFORMANCE_CYCLE.UPDATE,
        delete: API.PERFORMANCE_CYCLE.DELETE,
        dashboard: API.PERFORMANCE_CYCLE.DASHBOARD,
    },
    shift: {
        list: API.SHIFT.LIST,
        create: API.SHIFT.CREATE,
        byId: API.SHIFT.BY_ID,
        update: API.SHIFT.UPDATE,
        delete: API.SHIFT.DELETE,
    },
    shiftChangeRequest: {
        list: API.SHIFT_CHANGE_REQUEST.LIST,
        create: API.SHIFT_CHANGE_REQUEST.CREATE,
        byId: API.SHIFT_CHANGE_REQUEST.BY_ID,
        delete: API.SHIFT_CHANGE_REQUEST.DELETE,
        approve: API.SHIFT_CHANGE_REQUEST.APPROVE,
        approveById: API.SHIFT_CHANGE_REQUEST.APPROVE_BY_ID,
        reject: API.SHIFT_CHANGE_REQUEST.REJECT,
    },
    shiftPlanner: {
        list: API.SHIFT_PLANNER.LIST,
        create: API.SHIFT_PLANNER.CREATE,
        byId: API.SHIFT_PLANNER.BY_ID,
        update: API.SHIFT_PLANNER.UPDATE,
        delete: API.SHIFT_PLANNER.DELETE,
        publish: API.SHIFT_PLANNER.PUBLISH,
        copyWeek: API.SHIFT_PLANNER.COPY_WEEK,
        copyMonth: API.SHIFT_PLANNER.COPY_MONTH,
    },
    shiftRotation: {
        list: API.SHIFT_ROTATION.LIST,
        create: API.SHIFT_ROTATION.CREATE,
        byId: API.SHIFT_ROTATION.BY_ID,
        update: API.SHIFT_ROTATION.UPDATE,
        delete: API.SHIFT_ROTATION.DELETE,
    },
    shiftSwap: {
        list: API.SHIFT_SWAP.LIST,
        create: API.SHIFT_SWAP.CREATE,
        byId: API.SHIFT_SWAP.BY_ID,
        delete: API.SHIFT_SWAP.DELETE,
        employeeAccept: API.SHIFT_SWAP.EMPLOYEE_ACCEPT,
        employeeReject: API.SHIFT_SWAP.EMPLOYEE_REJECT,
        adminApprove: API.SHIFT_SWAP.ADMIN_APPROVE,
        adminReject: API.SHIFT_SWAP.ADMIN_REJECT,
    },
    shiftRoster: {
        list: API.SHIFT_ROSTER.LIST,
        create: API.SHIFT_ROSTER.CREATE,
        byId: API.SHIFT_ROSTER.BY_ID,
        update: API.SHIFT_ROSTER.UPDATE,
        delete: API.SHIFT_ROSTER.DELETE,
        byEmployee: API.SHIFT_ROSTER.BY_EMPLOYEE,
        bulk: API.SHIFT_ROSTER.BULK,
    },
    taxDeclaration: {
        list: API.TAX_DECLARATION.LIST,
        create: API.TAX_DECLARATION.CREATE,
        update: API.TAX_DECLARATION.UPDATE,
        byEmployee: API.TAX_DECLARATION.BY_EMPLOYEE,
        submit: API.TAX_DECLARATION.SUBMIT,
        approve: API.TAX_DECLARATION.APPROVE,
        delete: API.TAX_DECLARATION.DELETE,
    },
    taxDeclarationItem: {
        create: API.TAX_DECLARATION_ITEM.CREATE,
        update: API.TAX_DECLARATION_ITEM.UPDATE,
        byDeclaration: API.TAX_DECLARATION_ITEM.BY_DECLARATION,
        delete: API.TAX_DECLARATION_ITEM.DELETE,
    },
    taxProof: {
        upload: API.TAX_PROOF.UPLOAD,
        byItem: API.TAX_PROOF.BY_ITEM,
        approve: API.TAX_PROOF.APPROVE,
        reject: API.TAX_PROOF.REJECT,
        delete: API.TAX_PROOF.DELETE,
    },
    tds: {
        calculate: API.TDS.CALCULATE,
        byEmployee: API.TDS.BY_EMPLOYEE,
    },
    template: {
        list: API.TEMPLATE.LIST,
        create: API.TEMPLATE.CREATE,
        delete: API.TEMPLATE.DELETE,
        download: API.TEMPLATE.DOWNLOAD,
        setDefault: API.TEMPLATE.SET_DEFAULT,
    },

    templateModule: {
        list: API.TEMPLATE_MODULE.LIST,
        create: API.TEMPLATE_MODULE.CREATE,
        update: API.TEMPLATE_MODULE.UPDATE,
        delete: API.TEMPLATE_MODULE.DELETE,
    },

    workflow: {
        create: API.WORKFLOW.CREATE,
        addStep: API.WORKFLOW.ADD_STEP,
        list: API.WORKFLOW.LIST,
        steps: API.WORKFLOW.STEPS,
        pending: API.WORKFLOW.PENDING,
        history: API.WORKFLOW.HISTORY,
        approve: API.WORKFLOW.APPROVE,
    },
    form16: {
        generate: API.FORM16.GENERATE,
        byEmployee: API.FORM16.BY_EMPLOYEE,
        download: API.FORM16.DOWNLOAD,
        delete: API.FORM16.DELETE,
    },
    team: {
        list: API.TEAM.LIST,
        create: API.TEAM.CREATE,
        export: API.TEAM.EXPORT,
        byId: API.TEAM.GET_BY_ID,
        update: API.TEAM.UPDATE,
        delete: API.TEAM.DELETE,
        addMembers: API.TEAM.ADD_MEMBERS,
        removeMember: API.TEAM.REMOVE_MEMBER,
        updateReportingDays: API.TEAM.UPDATE_REPORTING_DAYS,
        uploadReportingDays: API.TEAM.UPLOAD_REPORTING_DAYS,
        uploadTeamReportingDays: API.TEAM.UPLOAD_TEAM_REPORTING_DAYS,
        downloadReportingDaysTemplate: API.TEAM.DOWNLOAD_REPORTING_DAYS_TEMPLATE,
        downloadTeamReportingDaysTemplate: API.TEAM.DOWNLOAD_TEAM_REPORTING_DAYS_TEMPLATE,
        updateWeeklyOff: API.TEAM.UPDATE_WEEKLY_OFF,
        memberOverride: API.TEAM.MEMBER_OVERRIDE,
        availableEmployees: API.TEAM.AVAILABLE_EMPLOYEES,
        managers: API.TEAM.MANAGERS,
        projects: {
            list: API.TEAM.PROJECT_TEAMS,
        },
        myTeam: API.TEAM.MY_TEAM,

    },
    tickets: {
        list: API.TICKETS.LIST,
        create: API.TICKETS.CREATE,
        byId: API.TICKETS.GET_BY_ID,
        byEmployee: API.TICKETS.BY_EMPLOYEE,
        update: API.TICKETS.UPDATE,
        delete: API.TICKETS.DELETE,
        updateStatus: API.TICKETS.UPDATE_STATUS,
        startWork: API.TICKETS.START_WORK,
        stopWork: API.TICKETS.STOP_WORK,
        autoAssign: API.TICKETS.AUTO_ASSIGN,
        myTickets: API.TICKETS.MY_TICKETS,
        pendingTickets: API.TICKETS.PENDING_TICKETS,
        export: API.TICKETS.EXPORT,
        exportProject: API.TICKETS.EXPORT_PROJECT,
        downloadTemplate: API.TICKETS.DOWNLOAD_TEMPLATE,
        bulkUpload: API.TICKETS.BULK_UPLOAD,
    },
    notifications: {
        admin: API.ADMIN_NOTIFICATION.LIST,
        adminRead: API.ADMIN_NOTIFICATION.READ,
        adminReadAll: API.ADMIN_NOTIFICATION.READ_ALL,
        user: API.USER_NOTIFICATION.LIST,
        userRead: API.USER_NOTIFICATION.READ,
        userReadAll: API.USER_NOTIFICATION.MARK_ALL,
    },
    payroll: {
        employees: API.EMPLOYEES.LIST,
        myPayslips: API.PAYSLIP.MY,
        recent: API.PAYSLIP.RECENT,
        generate: API.PAYSLIP.GENERATE,
        generateAll: API.PAYSLIP.GENERATE_ALL,
        sendAllEmails: API.PAYSLIP.SEND_ALL_EMAILS,
        preview: API.PAYSLIP.PREVIEW,
        download: API.PAYSLIP.DOWNLOAD,
        delete: API.PAYSLIP.DELETE,
        manualGenerate: API.PAYSLIP.MANUAL_GENERATE,
        salaryRegister: API.PAYSLIP.SALARY_REGISTER,
    },
    offerLetters: {
        list: "/OfferLetter",
        all: API.OFFER.LIST,
        generate: API.OFFER.GENERATE,
        calculateBreakup: API.OFFER.CALCULATE_BREAKUP,
        preview: API.OFFER.PREVIEW,
        send: API.OFFER.SEND,
        sendStatus: API.OFFER.SEND_STATUS,
        download: API.OFFER.DOWNLOAD,
        delete: API.OFFER.DELETE,
    },
    relievingLetters: {
        generate: API.RELIEVING_LETTER.GENERATE,
        all: API.RELIEVING_LETTER.GET_ALL,
        preview: API.RELIEVING_LETTER.PREVIEW,
        send: API.RELIEVING_LETTER.SEND,
        sendStatus: API.RELIEVING_LETTER.SEND_STATUS,
        download: API.RELIEVING_LETTER.DOWNLOAD,
        delete: API.RELIEVING_LETTER.DELETE,
    },
    RELIEVING_LETTER: API.RELIEVING_LETTER,
    reports: {
        all: API.REPORTS.ALL,
    },
    superAdminPermissions: {
        byOrg: API.SUPER_ADMIN_PERMISSIONS.BY_ORG,
        toggle: API.SUPER_ADMIN_PERMISSIONS.TOGGLE,
        tenantModules: API.SUPER_ADMIN_PERMISSIONS.TENANT_MODULES,
    },
    leaveBalance: {
        byEmployee: API.LEAVE_BALANCE.BALANCE,
        myLeaveBalance: API.LEAVE_BALANCE.MY_LEAVE_BALANCE,
    },
    // Normalized Logistics Suite API map pointing directly to API.LOGISTICS in this file.
    get logistics() {
        return API.LOGISTICS;
    },
};

export const buildApiUrl = (path) =>
    `${BASE_URL}/${normalizePath(path)}`;

export const buildServerUrl = (path) =>
    (() => {
        const rawPath = String(path || "").trim();

        if (!rawPath) {
            return "";
        }

        if (/^(https?:|blob:|data:)/i.test(rawPath)) {
            return rawPath;
        }

        if (isUnsafeLocalPath(rawPath)) {
            return "";
        }

        return `${SERVER_URL}/${normalizePath(rawPath)}`;
    })();
