// import React, { lazy, memo, Suspense, useEffect } from "react";
// import { Navigate, Route, Routes, useLocation } from "react-router-dom";
// import "./App.css";
// import PermissionRoute from "./routes/PermissionRoute";
// import RoleRoute from "./routes/RoleRoute";
// import { EMPLOYEE_EXIT_MODULE } from "./utils/authorization";
// import ProtectedRoute from "./routes/ProtectedRoute";
// import { usePermissionScope } from "./context/usePermissionScope";

// import GlobalUiController from "./components/GlobalUiController";
// import { AdminPermissionProvider } from "./context/AdminPermissionContext";
// import { EmployeePermissionProvider } from "./context/EmployeePermissionContext";
// import "react-toastify/dist/ReactToastify.css";
// import "./components/common/Toast/toast.css";
// import GlobalToastContainer from "./components/common/toast/GlobalToastContainer";
// import { getStoredToken } from "./utils/authStorage";
// import { hasRole, isEmployee } from "./utils/authorization";
// import { ROLES } from "./constants/roles";
// import {
//   clearSessionTimer,
//   handleAutoLogout,
//   isSessionExpired,
//   startSessionTimer,
// } from "./utils/sessionManager";
// import {
//   endPerformanceTimer,
//   startPerformanceTimer,
// } from "./utils/performance";
// import { recoverFromChunkLoadError } from "./utils/chunkLoadRecovery";
// import "./typography.css";
// import "./theme/theme-overrides.css";
// import "./mobile-palette.css";
// import "./status-system.css";
// import { PageSkeleton } from "./components/Skeletons";

// /* ================= HELPERS ================= */

// const PUBLIC_ROUTES = new Set([
//   "/",
//   "/privacy-policy",
//   "/account-deletion",
//   "/login",
//   "/register",
//   "/forgot-password",
//   "/otp",
//   "/reset-password",
//   "/privacy-policy",
// ]);

// const redirectToLoginIfNeeded = () => {
//   if (
//     typeof window !== "undefined" &&
//     !PUBLIC_ROUTES.has(window.location.pathname)
//   ) {
//     window.location.replace("/login");
//   }
// };

// // Optimization: split each route into its own chunk so login/first paint do not load every page.
// const lazyRoute = (routeName, loader) =>
//   lazy(() => {
//     const timerLabel = `route:${routeName}`;

//     startPerformanceTimer(timerLabel);

//     return Promise.resolve()
//       .then(loader)
//       .then(
//         (module) => {
//           endPerformanceTimer(timerLabel);
//           return module;
//         },
//         (error) => {
//           endPerformanceTimer(timerLabel);

//           if (recoverFromChunkLoadError(error)) {
//             return new Promise(() => {});
//           }

//           throw error;
//         }
//       );
//   });

// // Keep route transitions filled with a themed skeleton instead of a blank screen.
// const RouteFallback = memo(() => (
//   <div className="app-route-skeleton" style={{ padding: "24px" }}>
//     <PageSkeleton variant="dashboard" />
//   </div>
// ));

// const Register = lazyRoute("register", () => import("./Pages/loginpage/Register"));
// const LandingPage = lazyRoute("landing-page", () => import("./Pages/landing/LandingPage"));
// import PrivacyPolicy from "./Pages/landing/PrivacyPolicy";
// const AccountDeletion = lazyRoute("account-deletion", () => import("./Pages/landing/AccountDeletion"));
// const Login = lazyRoute("login", () => import("./Pages/loginpage/Login"));
// const ForgotPassword = lazyRoute("forgot-password", () => import("./Pages/loginpage/ForgotPassword"));
// const OtpVerification = lazyRoute("otp", () => import("./Pages/loginpage/OtpVerification"));
// const ResetPassword = lazyRoute("reset-password", () => import("./Pages/loginpage/ResetPassword"));

// const Dashboard = lazyRoute("dashboard", () => import("./dashboard/Dashboard"));
// // --- old: Admin Management component, replaced by Organizations ---
// // const SuperAdminClients = lazyRoute("super-admin-clients", () => import("./SuperAdmin/SuperAdminClients"));
// const Organizations = lazyRoute("organizations", () => import("./SuperAdmin/Organizations"));
// const Subscriptions = lazyRoute("subscriptions", () => import("./SuperAdmin/Subscriptions"));
// const SuperAdminSettingsWorkspace = lazyRoute("super-admin-settings-workspace", () => import("./SuperAdmin/SuperAdminSettingsWorkspace"));
// // const Billing = lazyRoute("billing", () => import("./SuperAdmin/Billing"));
// // const SuperAdminSettings = lazyRoute("super-admin-settings", () => import("./SuperAdmin/SuperAdminSettings"));
// const SuperAdminSearch = lazyRoute("super-admin-search", () => import("./SuperAdmin/SuperAdminSearch"));
// // const Support = lazyRoute("support", () => import("./SuperAdmin/Support"));
// const SuperAdminPermissions = lazyRoute("super-admin-permissions", () => import("./SuperAdmin/SuperAdminPermissions"));

// const EmployeeList = lazyRoute("employees", () => import("./Employees/EmployeeList"));
// const AddEmployee = lazyRoute("add-employee", () => import("./Employees/AddEmployee/AddEmployee"));
// const ScreenPermissions = lazyRoute("screen-permissions", () => import("./Employees/ScreenPermissions/ScreenPermissions"));
// const OnboardingDetails = lazyRoute("onboarding-details", () => import("./Onboarding/OnboardingDetails"));
// const AdminOnboardingList = lazyRoute("admin-onboarding-list", () => import("./Onboarding/AdminOnboardingList"));
// const AdminOnboardingDetails = lazyRoute("admin-onboarding-details", () => import("./Onboarding/AdminOnboardingDetails"));

// const Departments = lazyRoute("departments", () => import("./Departments/Departments"));
// const CompanyDetails = lazyRoute("company", () => import("./Company/CompanyDetails"));
// const Projects = lazyRoute("projects", () => import("./Company/Projects"));
// const ProjectDetails = lazyRoute("project-details", () => import("./Company/ProjectDetails"));
// const Holidays = lazyRoute("holidays", () => import("./Company/Holidays"));
// const UserHolidays = lazyRoute("user-holidays", () => import("./Company/UserHolidays"));

// const Roles = lazyRoute("roles", () => import("./Masters/Roles"));
// const Assets = lazyRoute("assets", () => import("./Masters/Assets"));
// const Clients = lazyRoute("clients", () => import("./Masters/Clients"));

// const Attendance = lazyRoute("attendance", () => import("./Attendance/Attendance"));
// const UserAttendance = lazyRoute("user-attendance", () => import("./Attendance/UserAttendance"));

// const LeaveManagement = lazyRoute("leave-management", () => import("./LeaveManagement/LeaveManagement"));
// const UserLeaveManagement = lazyRoute("user-leave-management", () => import("./LeaveManagement/UserLeaveManagement"));
// const Teams = lazyRoute("teams", () => import("./Teams/Teams"));
// const TeamDetails = lazyRoute("team-details", () => import("./Teams/TeamDetails"));
// const MyTeam = lazyRoute("my-team", () => import("./Teams/MyTeam"));

// const TicketManagement = lazyRoute("ticket-management", () => import("./TicketManagement/TicketManagement"));
// const MyTickets = lazyRoute("my-tickets", () => import("./TicketManagement/MyTickets"));
// const TicketDetails = lazyRoute("ticket-details", () => import("./TicketManagement/TicketDetails"));
// const EditTicket = lazyRoute("edit-ticket", () => import("./TicketManagement/EditTicket"));

// const Notifications = lazyRoute("notifications", () => import("./Notifications/Notifications"));
// const UserNotifications = lazyRoute("user-notifications", () => import("./Notifications/UserNotifications"));

// const Payroll = lazyRoute("payroll", () => import("./Payroll/Payroll"));
// const UserPayslip = lazyRoute("user-payslip", () => import("./Payroll/UserPayslip"));
// const Performance = lazyRoute("performance", () => import("./Performance/Performance"));
// const ApplyResignation = lazyRoute("apply-resignation", () => import("./Resignation/ApplyResignation"));
// const ResignationManagement = lazyRoute("resignation-management", () => import("./Resignation/ResignationManagement"));
// const ResignationDetails = lazyRoute("resignation-details", () => import("./Resignation/ResignationDetails"));
// const PendingClearances = lazyRoute("pending-clearances", () => import("./Clearance/ClearanceManagement"));
// const CompletedClearances = lazyRoute("completed-clearances", () => import("./Clearance/ClearanceManagement").then(m => ({ default: (props) => React.createElement(m.default, { ...props, completed: true }) })));
// const ExitInterviews = lazyRoute("exit-interviews", () => import("./ExitInterview/ExitInterviews"));
// const ExitInterviewDetails = lazyRoute("exit-interview-details", () => import("./ExitInterview/ExitInterviewDetails"));
// const Settlements = lazyRoute("settlements", () => import("./Settlement/Settlements"));
// const SettlementDetails = lazyRoute("settlement-details", () => import("./Settlement/SettlementDetails"));

// const OfferLetters = lazyRoute("offer-letters", () => import("./OfferLetters/OfferLetters"));
// const Reports = lazyRoute("reports", () => import("./Reports/Reports"));
// const SettingsPage = lazyRoute("settings", () => import("./Pages/Settings/SettingsPage"));
// const HrmsSettingsPage = lazyRoute("hrms-settings", () => import("./Pages/Settings/HrmsSettingsPage"));
// const TemplateSettingsPage = lazyRoute("template-settings", () =>
//   import("./Pages/Settings/HrmsSettingsPage").then((module) => ({
//     default: module.TemplateSettingsPage,
//   }))
// );
// const AccessDenied = lazyRoute("access-denied", () => import("./Pages/AccessDenied"));

// const MainLayout = lazyRoute("main-layout", () => import("./MainLayout"));

// /* ================= ROUTES ================= */

// const SessionController = () => {
//   const location = useLocation();

//   useEffect(() => {
//     if (!getStoredToken()) {
//       clearSessionTimer();
//       redirectToLoginIfNeeded();
//       return;
//     }

//     if (isSessionExpired()) {
//       handleAutoLogout({
//         reason: "SessionController detected an expired session",
//       });
//       return;
//     }

//     startSessionTimer();
//   }, [location.pathname, location.search]);

//   useEffect(() => {
//     const handleSessionCheck = () => {
//       if (!getStoredToken()) {
//         clearSessionTimer();
//         redirectToLoginIfNeeded();
//         return;
//       }

//       if (isSessionExpired()) {
//         handleAutoLogout({
//           reason: "SessionController detected an expired session",
//         });
//         return;
//       }

//       startSessionTimer();
//     };

//     const handleStorageChange = (event) => {
//       const authKeys = [
//         "token",
//         "authToken",
//         "jwtToken",
//         "refreshToken",
//         "loginTime",
//         "role",
//         "loginType",
//         "user",
//         "userId",
//         "adminId",
//         "adminEmail",
//         "employeeId",
//         "adminPermissions",
//         "rolePermissions",
//         "roleAllowedModules",
//         "roleModules",
//         "rolePermissionModules",
//         "employeePermissions",
//         "employeeAllowedModules",
//         "employeeModules",
//         "employeePermissionModules",
//         "allowedModules",
//         "modules",
//         "permissions",
//       ];

//       if (authKeys.includes(event.key)) {
//         handleSessionCheck();
//       }
//     };

//     handleSessionCheck();

//     window.addEventListener("focus", handleSessionCheck);
//     window.addEventListener("storage", handleStorageChange);
//     document.addEventListener("visibilitychange", handleSessionCheck);

//     return () => {
//       clearSessionTimer();
//       window.removeEventListener("focus", handleSessionCheck);
//       window.removeEventListener("storage", handleStorageChange);
//       document.removeEventListener("visibilitychange", handleSessionCheck);
//     };
//   }, []);

//   return null;
// };

// const AdminSettingsRoute = ({ children }) => (
//   <PermissionRoute module="Settings">{children}</PermissionRoute>
// );

// const ProtectedMainLayout = () => {
//   const permissionScope = usePermissionScope();

//   return <MainLayout permissionScope={permissionScope} />;
// };

// const ResignationDetailsRoute = () => {
//   const { authenticatedRole, canAccessModule } = usePermissionScope();
//   const employeeScoped = isEmployee(authenticatedRole) ||
//     (canAccessModule("My Resignation") && !canAccessModule("EmployeeExit"));
//   return employeeScoped ?
//     <PermissionRoute module="My Resignation"><ResignationDetails employeeScoped /></PermissionRoute> :
//     <PermissionRoute module="EmployeeExit"><ResignationDetails /></PermissionRoute>;
// };

// /* ================= APP ================= */

// function App() {
//   return (
//     <AdminPermissionProvider>
//       <EmployeePermissionProvider>
//         <GlobalToastContainer />
//         <GlobalUiController />
//         <SessionController />
//         <Suspense fallback={<RouteFallback />}>
//           <Routes>
//           <Route path="/" element={<LandingPage />} />
//            <Route path="/privacy-policy" element={<PrivacyPolicy />} />
//            <Route path="/account-deletion" element={<AccountDeletion />} />
//           <Route path="/login" element={<Login />} />
//           <Route path="/register" element={<Register />} />
//           <Route path="/forgot-password" element={<ForgotPassword />} />
//           <Route path="/otp" element={<OtpVerification />} />
//           <Route path="/reset-password" element={<ResetPassword />} />
//           <Route path="/access-denied" element={<AccessDenied />} />
//           <Route path="/403" element={<AccessDenied />} />
//           <Route path="/unauthorized" element={<Navigate to="/403" replace />} />

//           <Route
//             element={
//             <ProtectedRoute>
//                 <ProtectedMainLayout />
//               </ProtectedRoute>
//             }
//           >
//             {/* DASHBOARD */}
//             <Route path="/onboarding" element={<Navigate to="/onboarding/details" replace />} />
//             <Route path="/onboarding/details" element={<OnboardingDetails />} />

//             {/* DASHBOARD */}
//             <Route
//               path="/dashboard"
//               element={
//                 <PermissionRoute module="Dashboard">
//                   <Dashboard />
//                 </PermissionRoute>
//               }
//             />

//             {/* USER DASHBOARD */}
//             <Route
//               path="/user-dashboard"
//               element={<Navigate to="/dashboard" replace />}
//             />

//             <Route
//               path="/super-admin/dashboard"
//               element={
//                 <PermissionRoute module="Dashboard">
//                   <Dashboard />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/admin/dashboard"
//               element={
//                 <PermissionRoute module="Dashboard">
//                   <Dashboard />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/employee/dashboard"
//               element={
//                 <PermissionRoute module="Dashboard">
//                   <Dashboard />
//                 </PermissionRoute>
//               }
//             />

//             {/* --- old: Admin Management default, replaced by Organizations ---
//             <Route
//               path="/super-admin/administration"
//               element={<Navigate to="/super-admin/administration/admins" replace />}
//             />
//             */}
//             <Route
//               path="/super-admin/administration"
//               element={<Navigate to="/super-admin/administration/organizations" replace />}
//             />
//             {/* --- old: Admin Management route, replaced by Organizations ---
//             <Route
//               path="/super-admin/administration/admins"
//               element={
//                 <PermissionRoute module="Admin Management">
//                   <SuperAdminClients />
//                 </PermissionRoute>
//               }
//             />
//             */}
//             <Route
//               path="/super-admin/administration/organizations"
//               element={
//                 <PermissionRoute module="Admin Management">
//                   <Organizations />
//                 </PermissionRoute>
//               }
//             />
//             <Route
//               path="/super-admin/administration/subscriptions"
//               element={
//                 <PermissionRoute module="Subscription Management">
//                   <Subscriptions />
//                 </PermissionRoute>
//               }
//             />
//             <Route
//               path="/super-admin/administration/permissions"
//               element={
//                 <PermissionRoute module="Permissions">
//                   <SuperAdminPermissions />
//                 </PermissionRoute>
//               }
//             />
//             {/* <Route
//               path="/super-admin/billing"
//               element={
//                 isSuperAdmin() || isAdmin() ? (
//                   <Billing />
//                 ) : (
//                   <Navigate to="/403" replace />
//                 )
//               }
//             /> */}
//             <Route
//               path="/super-admin/settings"
//               element={<Navigate to="/superadmin/settings" replace />}
//             />
//             <Route
//               path="/superadmin/settings"
//               element={
//                 <RoleRoute allowedRoles={[ROLES.SUPER_ADMIN]}>
//                   <SuperAdminSettingsWorkspace />
//                 </RoleRoute>
//               }
//             />
//             <Route
//               path="/super-admin/search"
//               element={
//                 <RoleRoute allowedRoles={[ROLES.SUPER_ADMIN]}>
//                   <SuperAdminSearch />
//                 </RoleRoute>
//               }
//             />
//             {/* --- old: legacy Admin Management route, replaced by Organizations ---
//             <Route
//               path="/admin-management"
//               element={
//                 <PermissionRoute module="Admin Management">
//                   <SuperAdminClients />
//                 </PermissionRoute>
//               }
//             />
//             */}
//             <Route
//               path="/subscription-management"
//               element={
//                 <PermissionRoute module="Subscription Management">
//                   <Subscriptions />
//                 </PermissionRoute>
//               }
//             />
//             <Route
//               path="/permissions"
//               element={
//                 <PermissionRoute module="Permissions">
//                   <SuperAdminPermissions />
//                 </PermissionRoute>
//               }
//             />
//             <Route
//               path="/super-admin/*"
//               element={<Navigate to="/super-admin/dashboard" replace />}
//             />

//             {/* EMPLOYEES */}
//             <Route
//               path="/employees"
//               element={
//                 <PermissionRoute module="Employees">
//                   <EmployeeList />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/employee-permissions/:id/:roleName"
//               element={
//                 <PermissionRoute module="Screen Permissions">
//                   <ScreenPermissions />
//                 </PermissionRoute>
//               }
//             />

//             {/* ADD EMPLOYEE ROUTES */}
//             <Route
//               path="/add-employee"
//               element={
//                 hasRole(ROLES.USER, ROLES.EMPLOYEE) ? (
//                   <AddEmployee />
//                 ) : (
//                   <PermissionRoute module="Add Employee">
//                     <AddEmployee />
//                   </PermissionRoute>
//                 )
//               }
//             />

//             {/* VIEW / EDIT EMPLOYEE FULL DETAIL */}
//             <Route
//               path="/add-employee/:id"
//               element={
//                 <PermissionRoute module="Add Employee">
//                   <AddEmployee />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/departments"
//               element={
//                 <PermissionRoute module="Departments">
//                   <Departments />
//                 </PermissionRoute>
//               }
//             />

//             {/* COMPANY */}
//             <Route
//               path="/company"
//               element={
//                 <PermissionRoute module="Company Details">
//                   <CompanyDetails />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/projects"
//               element={
//                 <PermissionRoute module="Projects">
//                   <Projects />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/admin/onboarding"
//               element={
//                 <PermissionRoute module="Onboarding List">
//                   <AdminOnboardingList />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/admin/onboarding/:onboardingId"
//               element={
//                 <PermissionRoute module="Onboarding List">
//                   <AdminOnboardingDetails />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/roles/:roleName"
//               element={
//                 <PermissionRoute module="Screen Permissions">
//                   <ScreenPermissions />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/projects/:projectId"
//               element={
//                 <PermissionRoute module="Projects">
//                   <ProjectDetails />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/holidays"
//               element={
//                 <PermissionRoute module="Holidays">
//                   <Holidays />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/user-holidays"
//               element={
//                 <PermissionRoute module="User Holidays">
//                   <UserHolidays />
//                 </PermissionRoute>
//               }
//             />

//             {/* MASTERS */}
//             <Route
//               path="/roles"
//               element={
//                 <PermissionRoute module="Roles">
//                   <Roles />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/assets"
//               element={
//                 <PermissionRoute module="Assets">
//                   <Assets />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/clients"
//               element={
//                 <PermissionRoute module="Clients">
//                   <Clients />
//                 </PermissionRoute>
//               }
//             />

//             {/* ATTENDANCE */}
//             <Route
//               path="/attendance"
//               element={
//                 <PermissionRoute module="Attendance">
//                   <Attendance />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/user-attendance"
//               element={
//                 <PermissionRoute module="User Attendance">
//                   <UserAttendance />
//                 </PermissionRoute>
//               }
//             />

//             {/* TEAMS */}
//             <Route
//               path="/teams"
//               element={
//                 <PermissionRoute module="Teams">
//                   <Teams />
//                 </PermissionRoute>
//               }
//             />
//             <Route
//               path="/teams/:teamId"
//               element={
//                 <PermissionRoute module="Teams">
//                   <TeamDetails />
//                 </PermissionRoute>
//               }
//             />
//             <Route
//               path="/my-team"
//               element={<MyTeam />}
//             />

//             {/* LEAVE */}
//             <Route
//               path="/leave-management"
//               element={
//                 <PermissionRoute module="Leave Management">
//                   <LeaveManagement />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/user-leave-management"
//               element={
//                 <PermissionRoute module="User Leave Management">
//                   <UserLeaveManagement />
//                 </PermissionRoute>
//               }
//             />

//             {/* TICKETS */}
//             <Route
//               path="/admin/tickets"
//               element={
//                 <PermissionRoute module="All Tickets">
//                   <TicketManagement />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/admin/tickets/:ticketId"
//               element={
//                 <PermissionRoute module="All Tickets">
//                   <TicketDetails />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/admin/tickets/edit/:ticketId"
//               element={
//                 <PermissionRoute module="All Tickets">
//                   <EditTicket />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/employee/my-tickets"
//               element={
//                 <PermissionRoute module="My Tickets">
//                   <MyTickets />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/employee/my-tickets/:ticketId"
//               element={
//                 <PermissionRoute module="My Tickets">
//                   <MyTickets />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/employee/my-tickets/edit/:ticketId"
//               element={
//                 <PermissionRoute module="My Tickets">
//                   <EditTicket />
//                 </PermissionRoute>
//               }
//             />

//             {/* PAYROLL */}
//             <Route
//               path="/payroll"
//               element={
//                 <PermissionRoute module="Payroll">
//                   <Payroll />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/user-payslip"
//               element={
//                 <PermissionRoute module="User Payslip">
//                   <UserPayslip />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/performance"
//               element={
//                 <PermissionRoute module="Performance">
//                   <Performance />
//                 </PermissionRoute>
//               }
//             />
//             <Route path="/apply-resignation" element={<PermissionRoute module="My Resignation"><ApplyResignation /></PermissionRoute>} />
//             <Route path="/resignations" element={<PermissionRoute module="EmployeeExit"><ResignationManagement /></PermissionRoute>} />
//             <Route path="/resignations/:id" element={<ResignationDetailsRoute />} />
//             <Route path="/clearances/pending" element={<PermissionRoute module="Employee Clearance"><PendingClearances /></PermissionRoute>} />
//             <Route path="/clearances/completed" element={<PermissionRoute module="Employee Clearance"><CompletedClearances /></PermissionRoute>} />
//             <Route path="/exit-interviews" element={<PermissionRoute module="Exit Interview"><ExitInterviews /></PermissionRoute>} />
//             <Route path="/exit-interviews/:id" element={<PermissionRoute module="Exit Interview"><ExitInterviewDetails /></PermissionRoute>} />
//             <Route path="/settlements" element={<PermissionRoute module={EMPLOYEE_EXIT_MODULE}><Settlements /></PermissionRoute>} />
//             <Route path="/settlements/:id" element={isEmployee() ? <PermissionRoute module="My Resignation"><SettlementDetails /></PermissionRoute> : <PermissionRoute module={EMPLOYEE_EXIT_MODULE}><SettlementDetails /></PermissionRoute>} />

//             {/* OTHER */}
//             <Route
//               path="/notifications"
//               element={
//                 <PermissionRoute module="Notifications">
//                   <Notifications />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/user-notifications"
//               element={
//                 <PermissionRoute module="User Notifications">
//                   <UserNotifications />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/offer-letters"
//               element={
//                 <PermissionRoute module="Offer Letters">
//                   <OfferLetters />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/reports"
//               element={
//                 <PermissionRoute module="Reports">
//                   <Reports />
//                 </PermissionRoute>
//               }
//             />

//             <Route
//               path="/settings"
//               element={
//                 <AdminSettingsRoute>
//                   <SettingsPage />
//                 </AdminSettingsRoute>
//               }
//             />
//             <Route
//               path="/settings/resignation"
//               element={
//                 <AdminSettingsRoute>
//                   <HrmsSettingsPage moduleKey="resignation" />
//                 </AdminSettingsRoute>
//               }
//             />
//             <Route
//               path="/settings/employee-clearance"
//               element={
//                 <AdminSettingsRoute>
//                   <HrmsSettingsPage moduleKey="employeeClearance" />
//                 </AdminSettingsRoute>
//               }
//             />
//             <Route
//               path="/settings/exit-interview"
//               element={
//                 <AdminSettingsRoute>
//                   <HrmsSettingsPage moduleKey="exitInterview" />
//                 </AdminSettingsRoute>
//               }
//             />
//             <Route
//               path="/settings/full-final-settlement"
//               element={
//                 <AdminSettingsRoute>
//                   <HrmsSettingsPage moduleKey="fullFinalSettlement" />
//                 </AdminSettingsRoute>
//               }
//             />
//             <Route
//               path="/settings/shift"
//               element={
//                 <AdminSettingsRoute>
//                   <HrmsSettingsPage shiftMode />
//                 </AdminSettingsRoute>
//               }
//             />
//             <Route
//               path="/settings/templates"
//               element={
//                 <AdminSettingsRoute>
//                   <TemplateSettingsPage />
//                 </AdminSettingsRoute>
//               }
//             />
//           </Route>

//           </Routes>
//         </Suspense>
//       </EmployeePermissionProvider>
//     </AdminPermissionProvider>
//   );
// }

// export default App;
import React, { lazy, memo, Suspense, useEffect } from "react";
import { Navigate, Route, Routes, useLocation } from "react-router-dom";
import "./App.css";
import PermissionRoute from "./routes/PermissionRoute";
import RoleRoute from "./routes/RoleRoute";
import { EMPLOYEE_EXIT_MODULE } from "./utils/authorization";
import ProtectedRoute from "./routes/ProtectedRoute";
import { usePermissionScope } from "./context/usePermissionScope";

import GlobalUiController from "./components/GlobalUiController";
import { useTenantFeatures } from "./context/TenantFeatureContext";
import LogisticsErrorBoundary from "./Logistics/components/shared/LogisticsErrorBoundary";
import { isSuperAdmin, modulePermissionMatches } from "./utils/authorization";
import "react-toastify/dist/ReactToastify.css";
import "./components/common/Toast/toast.css";
import GlobalToastContainer from "./components/common/Toast/GlobalToastContainer";
import { getStoredToken } from "./utils/authStorage";
import { hasRole, isEmployee } from "./utils/authorization";
import { ROLES } from "./constants/roles";
import {
  clearSessionTimer,
  handleAutoLogout,
  isSessionExpired,
  startSessionTimer,
} from "./utils/sessionManager";
import {
  endPerformanceTimer,
  startPerformanceTimer,
} from "./utils/performance";
import { recoverFromChunkLoadError } from "./utils/chunkLoadRecovery";
import "./typography.css";
import "./theme/theme-overrides.css";
import "./mobile-palette.css";
import "./status-system.css";
import { PageSkeleton } from "./components/Skeletons";

/* ================= HELPERS ================= */

const PUBLIC_ROUTES = new Set([
  "/",
  "/privacy-policy",
  "/terms-and-conditions",
  "/terms",
  "/account-deletion",
  "/login",
  "/register",
  "/forgot-password",
  "/otp",
  "/reset-password",
]);

const normalizeRoutePath = (pathname) => {
  const normalized = String(pathname || "/")
    .trim()
    .toLowerCase()
    .replace(/\/+$/, "");

  return normalized || "/";
};

const isPublicRoute = (pathname) =>
  PUBLIC_ROUTES.has(normalizeRoutePath(pathname));

const redirectToLoginIfNeeded = () => {
  if (
    typeof window !== "undefined" &&
    !isPublicRoute(window.location.pathname)
  ) {
    window.location.replace("/login");
  }
};

// Optimization: split each route into its own chunk so login/first paint do not load every page.
const lazyRoute = (routeName, loader) =>
  lazy(() => {
    const timerLabel = `route:${routeName}`;

    startPerformanceTimer(timerLabel);

    return Promise.resolve()
      .then(loader)
      .then(
        (module) => {
          endPerformanceTimer(timerLabel);
          return module;
        },
        (error) => {
          endPerformanceTimer(timerLabel);

          if (recoverFromChunkLoadError(error)) {
            return new Promise(() => { });
          }

          throw error;
        }
      );
  });

// Keep route transitions filled with a themed skeleton instead of a blank screen.
const RouteFallback = memo(() => (
  <div className="app-route-skeleton" style={{ padding: "24px" }}>
    <PageSkeleton variant="dashboard" />
  </div>
));

const Register = lazyRoute("register", () => import("./Pages/loginpage/Register"));
const LandingPage = lazyRoute("landing-page", () => import("./Pages/landing/LandingPage"));
import PrivacyPolicy from "./Pages/landing/PrivacyPolicy";
import TermsOfService from "./Pages/landing/TermsOfService";
const AccountDeletion = lazyRoute("account-deletion", () => import("./Pages/landing/AccountDeletion"));
const Login = lazyRoute("login", () => import("./Pages/loginpage/Login"));
const ForgotPassword = lazyRoute("forgot-password", () => import("./Pages/loginpage/ForgotPassword"));
const OtpVerification = lazyRoute("otp", () => import("./Pages/loginpage/OtpVerification"));
const ResetPassword = lazyRoute("reset-password", () => import("./Pages/loginpage/ResetPassword"));

const Dashboard = lazyRoute("dashboard", () => import("./dashboard/Dashboard"));
// --- old: Admin Management component, replaced by Organizations ---
// const SuperAdminClients = lazyRoute("super-admin-clients", () => import("./SuperAdmin/SuperAdminClients"));
const Organizations = lazyRoute("organizations", () => import("./SuperAdmin/Organizations"));
const Subscriptions = lazyRoute("subscriptions", () => import("./SuperAdmin/Subscriptions"));
const SuperAdminSettingsWorkspace = lazyRoute("super-admin-settings", () => import("./SuperAdmin/SuperAdminSettingsWorkspace"));
const DemoRequests = lazyRoute("demo-requests", () => import("./SuperAdmin/DemoRequests"));
// const Billing = lazyRoute("billing", () => import("./SuperAdmin/Billing"));
// const SuperAdminSettings = lazyRoute("super-admin-settings", () => import("./SuperAdmin/SuperAdminSettings"));
const SuperAdminSearch = lazyRoute("super-admin-search", () => import("./SuperAdmin/SuperAdminSearch"));
const SuperAdminProfile = lazyRoute("super-admin-profile", () => import("./SuperAdmin/SuperAdminProfile"));
// const Support = lazyRoute("support", () => import("./SuperAdmin/Support"));
const SuperAdminPermissions = lazyRoute("super-admin-permissions", () => import("./SuperAdmin/SuperAdminPermissions"));
const AuditLogs = lazyRoute("audit-logs", () => import("./AuditLogs/AuditLogs"));

const EmployeeList = lazyRoute("employees", () => import("./Employees/EmployeeList"));
const AddEmployee = lazyRoute("add-employee", () => import("./Employees/AddEmployee/AddEmployee"));
const ScreenPermissions = lazyRoute("screen-permissions", () => import("./Employees/ScreenPermissions/ScreenPermissions"));
const OnboardingDetails = lazyRoute("onboarding-details", () => import("./Onboarding/OnboardingDetails"));
const AdminOnboardingList = lazyRoute("admin-onboarding-list", () => import("./Onboarding/AdminOnboardingList"));
const AdminOnboardingDetails = lazyRoute("admin-onboarding-details", () => import("./Onboarding/AdminOnboardingDetails"));

const Departments = lazyRoute("departments", () => import("./Departments/Departments"));
const CompanyDetails = lazyRoute("company", () => import("./Company/CompanyDetails"));
const LogisticsModulePage = lazyRoute("logistics-module", () => import("./Logistics/LogisticsModulePage"));
const LogisticsDashboardPage = lazyRoute("logistics-dashboard", () => import("./Logistics/dashboard/LogisticsDashboardPage"));
const FreightBillingPage = lazyRoute("logistics-billing", () => import("./Logistics/billing/FreightBillingPage"));
const ExpensesSettlementsPage = lazyRoute("logistics-expenses", () => import("./Logistics/expenses/ExpensesSettlementsPage"));
const LogisticsReportsPage = lazyRoute("logistics-reports", () => import("./Logistics/LogisticsReports"));
const LogisticsSettingsPage = lazyRoute("logistics-settings", () => import("./Logistics/settings/LogisticsSettingsPage"));
const LogisticsMastersPage = lazyRoute("logistics-masters", () => import("./Logistics/masters/LogisticsMastersPage"));
const FleetManagementPage = lazyRoute("logistics-fleet", () => import("./Logistics/fleet/FleetManagementPage"));
const DriverManagementPage = lazyRoute("logistics-drivers", () => import("./Logistics/drivers/DriverManagementPage"));
// Bookings (#1005), Bulk Import Batches, & Consignments/LR (#1004) workflow routes
const BookingManagementPage = lazyRoute("logistics-bookings", () => import("./Logistics/bookings/BookingManagementPage"));
const ConsignmentsPage = lazyRoute("logistics-consignments", () => import("./Pages/logistics/ConsignmentsPage"));
const DispatchPage = lazyRoute("logistics-dispatch", () => import("./Pages/logistics/DispatchPage"));
const LiveTrackingPage = lazyRoute("logistics-tracking", () => import("./Pages/logistics/LiveTrackingPage"));
const DriverMobileAppPage = lazyRoute("logistics-driver-app", () => import("./Pages/logistics/DriverMobileAppPage"));
const PodSyncPage = lazyRoute("logistics-pod-sync", () => import("./Pages/logistics/PodSyncPage"));
const EmsTicketsPage = lazyRoute("logistics-ems-tickets", () => import("./Pages/logistics/EmsTicketsPage"));
const WarehouseInboundPage = lazyRoute("logistics-warehouse-inbound", () => import("./Pages/logistics/warehouse/WarehouseInboundPage"));
const WarehouseOutboundPage = lazyRoute("logistics-warehouse-outbound", () => import("./Pages/logistics/warehouse/WarehouseOutboundPage"));
// Reports (#1013) & Documents/Contracts (LR + Trip Sheet PDF) routes
const DocumentsContractsPage = lazyRoute("logistics-documents", () => import("./Pages/logistics/DocumentsContractsPage"));
const ComplianceManagementPage = lazyRoute("logistics-compliance", () => import("./Logistics/compliance/ComplianceManagementPage"));
const Projects = lazyRoute("projects", () => import("./Company/Projects"));
const ProjectDetails = lazyRoute("project-details", () => import("./Company/ProjectDetails"));
const Holidays = lazyRoute("holidays", () => import("./Company/Holidays"));
const UserHolidays = lazyRoute("user-holidays", () => import("./Company/UserHolidays"));

const Roles = lazyRoute("roles", () => import("./Masters/Roles"));
const Assets = lazyRoute("assets", () => import("./Masters/Assets"));
const Clients = lazyRoute("clients", () => import("./Masters/Clients"));

const Attendance = lazyRoute("attendance", () => import("./Attendance/Attendance"));
const UserAttendance = lazyRoute("user-attendance", () => import("./Attendance/UserAttendance"));

const LeaveManagement = lazyRoute("leave-management", () => import("./LeaveManagement/LeaveManagement"));
const UserLeaveManagement = lazyRoute("user-leave-management", () => import("./LeaveManagement/UserLeaveManagement"));
const Teams = lazyRoute("teams", () => import("./Teams/Teams"));
const TeamDetails = lazyRoute("team-details", () => import("./Teams/TeamDetails"));
const MyTeam = lazyRoute("my-team", () => import("./Teams/MyTeam"));

const TicketManagement = lazyRoute("ticket-management", () => import("./TicketManagement/TicketManagement"));
const MyTickets = lazyRoute("my-tickets", () => import("./TicketManagement/MyTickets"));
const TicketDetails = lazyRoute("ticket-details", () => import("./TicketManagement/TicketDetails"));
const EditTicket = lazyRoute("edit-ticket", () => import("./TicketManagement/EditTicket"));

const Notifications = lazyRoute("notifications", () => import("./Notifications/Notifications"));
const UserNotifications = lazyRoute("user-notifications", () => import("./Notifications/UserNotifications"));

const Payroll = lazyRoute("payroll", () => import("./Payroll/Payroll"));
const UserPayslip = lazyRoute("user-payslip", () => import("./Payroll/UserPayslip"));
const Performance = lazyRoute("performance", () => import("./Performance/Performance"));
const ApplyResignation = lazyRoute("apply-resignation", () => import("./Resignation/ApplyResignation"));
const ResignationManagement = lazyRoute("resignation-management", () => import("./Resignation/ResignationManagement"));
const ResignationDetails = lazyRoute("resignation-details", () => import("./Resignation/ResignationDetails"));
const PendingClearances = lazyRoute("pending-clearances", () => import("./Clearance/ClearanceManagement"));
const CompletedClearances = lazyRoute("completed-clearances", () => import("./Clearance/ClearanceManagement").then(m => ({ default: (props) => React.createElement(m.default, { ...props, completed: true }) })));
const ExitInterviews = lazyRoute("exit-interviews", () => import("./ExitInterview/ExitInterviews"));
const ExitInterviewDetails = lazyRoute("exit-interview-details", () => import("./ExitInterview/ExitInterviewDetails"));
const Settlements = lazyRoute("settlements", () => import("./Settlement/Settlements"));
const SettlementDetails = lazyRoute("settlement-details", () => import("./Settlement/SettlementDetails"));

const OfferLetters = lazyRoute("offer-letters", () => import("./OfferLetters/OfferLetters"));
const Reports = lazyRoute("reports", () => import("./Reports/Reports"));
const SettingsPage = lazyRoute("settings", () => import("./Pages/Settings/SettingsPage"));
const HrmsSettingsPage = lazyRoute("hrms-settings", () => import("./Pages/Settings/HrmsSettingsPage"));
const TemplateSettingsPage = lazyRoute("template-settings", () =>
  import("./Pages/Settings/HrmsSettingsPage").then((module) => ({
    default: module.TemplateSettingsPage,
  }))
);
const AccessDenied = lazyRoute("access-denied", () => import("./Pages/AccessDenied"));

const MainLayout = lazyRoute("main-layout", () => import("./MainLayout"));

/* ================= ROUTES ================= */

const SessionController = () => {
  const location = useLocation();

  useEffect(() => {
    if (!getStoredToken()) {
      clearSessionTimer();
      redirectToLoginIfNeeded();
      return;
    }

    if (isSessionExpired()) {
      handleAutoLogout({
        redirect:
          typeof window === "undefined"
            ? true
            : !isPublicRoute(window.location.pathname),
        reason: "SessionController detected an expired session",
      });
      return;
    }

    startSessionTimer();
  }, [location.pathname, location.search]);

  useEffect(() => {
    const handleSessionCheck = () => {
      if (!getStoredToken()) {
        clearSessionTimer();
        redirectToLoginIfNeeded();
        return;
      }

      if (isSessionExpired()) {
        handleAutoLogout({
          redirect:
            typeof window === "undefined"
              ? true
              : !isPublicRoute(window.location.pathname),
          reason: "SessionController detected an expired session",
        });
        return;
      }

      startSessionTimer();
    };

    const handleStorageChange = (event) => {
      const authKeys = [
        "token",
        "authToken",
        "jwtToken",
        "refreshToken",
        "loginTime",
        "role",
        "loginType",
        "user",
        "userId",
        "adminId",
        "adminEmail",
        "employeeId",
        "adminPermissions",
        "rolePermissions",
        "roleAllowedModules",
        "roleModules",
        "rolePermissionModules",
        "employeePermissions",
        "employeeAllowedModules",
        "employeeModules",
        "employeePermissionModules",
        "allowedModules",
        "modules",
        "permissions",
      ];

      if (authKeys.includes(event.key)) {
        handleSessionCheck();
      }
    };

    handleSessionCheck();

    window.addEventListener("focus", handleSessionCheck);
    window.addEventListener("storage", handleStorageChange);
    document.addEventListener("visibilitychange", handleSessionCheck);

    return () => {
      clearSessionTimer();
      window.removeEventListener("focus", handleSessionCheck);
      window.removeEventListener("storage", handleStorageChange);
      document.removeEventListener("visibilitychange", handleSessionCheck);
    };
  }, []);

  return null;
};

const AdminSettingsRoute = ({ children }) => (
  <PermissionRoute module="Settings">{children}</PermissionRoute>
);

const ProtectedMainLayout = () => {
  const permissionScope = usePermissionScope();

  return <MainLayout permissionScope={permissionScope} />;
};

const ResignationDetailsRoute = () => {
  const { authenticatedRole, canAccessModule } = usePermissionScope();
  const employeeScoped = isEmployee(authenticatedRole) ||
    (canAccessModule("My Resignation") && !canAccessModule("EmployeeExit"));
  return employeeScoped ?
    <PermissionRoute module="My Resignation"><ResignationDetails employeeScoped /></PermissionRoute> :
    <PermissionRoute module="EmployeeExit"><ResignationDetails /></PermissionRoute>;
};

const LOGISTICS_ROUTE_MODULES = [
  { path: "/logistics/dashboard", moduleId: 1001, moduleName: "Logistics Dashboard", description: "Logistics operations overview, active dispatches, and KPI summary." },
  { path: "/logistics/masters", moduleId: 1002, moduleName: "Logistics Masters", description: "Configure vehicle types, material categories, customers, locations, routes, and commercial rate cards." },
  { path: "/logistics/fleet", moduleId: 1003, moduleName: "Fleet Management", description: "Manage vehicles, compliance documents, maintenance schedules, and fuel logs." },
  { path: "/logistics/drivers", moduleId: 1004, moduleName: "Driver Management", description: "Onboard employee drivers, verify licences, assign vehicles, and log duty hours." },
  { path: "/logistics/bookings", moduleId: 1005, moduleName: "Booking Management", description: "Create, review, approve, and manage freight and delivery bookings." },
  { path: "/logistics/dispatch", moduleId: 1006, moduleName: "Dispatch & Trips", description: "Assign loads to eligible vehicles and drivers and confirm trip dispatches." },
  { path: "/logistics/tracking", moduleId: 1007, moduleName: "Live Tracking", description: "Monitor live trip locations, geofence checkpoints, and milestone events." },
  { path: "/logistics/driver-app", moduleId: 1008, moduleName: "Driver Mobile App", description: "Driver trip execution, check-in/out, and field delivery proof tools." },
  { path: "/logistics/warehouse", moduleId: 1009, moduleName: "Warehouse Management", description: "Manage warehouse docks, staging lanes, and inbound/outbound operations." },
  { path: "/logistics/expenses", moduleId: 1010, moduleName: "Expenses & Settlements", description: "Track trip expenses, advances, and driver settlements." },
  { path: "/logistics/billing", moduleId: 1011, moduleName: "Freight & Billing", description: "Manage freight invoicing, charges, approvals, and exports." },
  { path: "/logistics/compliance", moduleId: 1012, moduleName: "Compliance & Safety", description: "Inspection checklists, pre-dispatch inspections, incidents, claims, and safety violations." },
  { path: "/logistics/reports", moduleId: 1013, moduleName: "Logistics Reports", description: "Generate, view, export, and download logistics operational reports." },
  { path: "/logistics/settings", moduleId: 1014, moduleName: "Logistics Settings", description: "Configure Logistics compliance rules and operational number sequences." }
];

const LogisticsGuardedRoute = ({
  moduleId,
  moduleName,
  alternateModuleIds = [],
  alternateModuleNames = [],
  children,
}) => {
  const { allowedModules = [], isReady, loadingPermissions } = usePermissionScope();
  const { isLogisticsEnabled, loadingTenantFeatures } = useTenantFeatures();

  const renderGuardedContent = () => (
    <LogisticsErrorBoundary moduleName={moduleName}>
      <Suspense fallback={<RouteFallback />}>{children}</Suspense>
    </LogisticsErrorBoundary>
  );

  if (isSuperAdmin()) {
    return renderGuardedContent();
  }

  if (loadingTenantFeatures || !isReady || loadingPermissions) {
    return <RouteFallback />;
  }

  if (!isLogisticsEnabled) {
    return <Navigate to="/403" replace />;
  }

  const candidateIds = [moduleId, ...alternateModuleIds]
    .filter((id) => id !== undefined && id !== null)
    .map((id) => Number(id));
  const candidateNames = [moduleName, ...alternateModuleNames].filter(Boolean);

  const hasPermissionForLogistics = allowedModules.some((permission) => {
    const idMatch = candidateIds.includes(
      Number(permission?.moduleId ?? permission?.ModuleId ?? 0)
    );
    const permModuleName = permission?.moduleName ?? permission?.ModuleName ?? "";
    const nameMatch = candidateNames.some((name) =>
      modulePermissionMatches(permModuleName, name)
    );
    if (!idMatch && !nameMatch) {
      return false;
    }
    return Boolean(permission?.canAccess || permission?.canView);
  });

  if (!hasPermissionForLogistics) {
    return <Navigate to="/403" replace />;
  }

  return renderGuardedContent();
};

/* ================= APP ================= */

function App() {
  return (
    <>
      <GlobalToastContainer />
      <GlobalUiController />
      <SessionController />
      <Suspense fallback={<RouteFallback />}>
        <Routes>
            <Route path="/" element={<LandingPage />} />
            <Route path="/privacy-policy" element={<PrivacyPolicy />} />
            <Route path="/terms-of-service" element={<TermsOfService />} />
            <Route path="/terms-and-conditions" element={<TermsOfService />} />
            <Route path="/terms" element={<TermsOfService />} />
            <Route path="/account-deletion" element={<AccountDeletion />} />
            <Route path="/login" element={<Login />} />
            <Route path="/register" element={<Register />} />
            <Route path="/forgot-password" element={<ForgotPassword />} />
            <Route path="/otp" element={<OtpVerification />} />
            <Route path="/reset-password" element={<ResetPassword />} />
            <Route path="/access-denied" element={<AccessDenied />} />
            <Route path="/403" element={<AccessDenied />} />
            <Route path="/unauthorized" element={<Navigate to="/403" replace />} />

            <Route
              element={
                <ProtectedRoute>
                  <ProtectedMainLayout />
                </ProtectedRoute>
              }
            >
              {/* DASHBOARD */}
              <Route path="/onboarding" element={<Navigate to="/onboarding/details" replace />} />
              <Route path="/onboarding/details" element={<OnboardingDetails />} />

              {/* DASHBOARD */}
              <Route
                path="/dashboard"
                element={<Dashboard />}
              />

              {/* USER DASHBOARD */}
              <Route
                path="/user-dashboard"
                element={<Navigate to="/dashboard" replace />}
              />

              <Route
                path="/super-admin/dashboard"
                element={
                  <RoleRoute allowedRoles={[ROLES.SUPER_ADMIN]}>
                    <Dashboard />
                  </RoleRoute>
                }
              />

              <Route
                path="/super-admin/profile"
                element={
                  <RoleRoute allowedRoles={[ROLES.SUPER_ADMIN]}>
                    <SuperAdminProfile />
                  </RoleRoute>
                }
              />

              <Route
                path="/super-admin/demo-requests"
                element={
                  <RoleRoute allowedRoles={[ROLES.SUPER_ADMIN]}>
                    <DemoRequests />
                  </RoleRoute>
                }
              />

              <Route
                path="/admin/dashboard"
                element={
                  <RoleRoute allowedRoles={[ROLES.ADMIN, ROLES.SUPER_ADMIN]}>
                    <Dashboard />
                  </RoleRoute>
                }
              />

              <Route
                path="/employee/dashboard"
                element={<Dashboard />}
              />

              {/* --- old: Admin Management default, replaced by Organizations ---
            <Route
              path="/super-admin/administration"
              element={<Navigate to="/super-admin/administration/admins" replace />}
            />
            */}
              <Route
                path="/super-admin/administration"
                element={<Navigate to="/super-admin/administration/organizations" replace />}
              />
              {/* --- old: Admin Management route, replaced by Organizations ---
            <Route
              path="/super-admin/administration/admins"
              element={
                <PermissionRoute module="Admin Management">
                  <SuperAdminClients />
                </PermissionRoute>
              }
            />
            */}
              <Route
                path="/super-admin/administration/organizations"
                element={
                  <PermissionRoute module="Admin Management">
                    <Organizations />
                  </PermissionRoute>
                }
              />
              <Route
                path="/super-admin/administration/subscriptions"
                element={
                  <PermissionRoute module="Subscription Management">
                    <Subscriptions />
                  </PermissionRoute>
                }
              />
              <Route
                path="/super-admin/administration/permissions"
                element={
                  <PermissionRoute module="Permissions">
                    <SuperAdminPermissions />
                  </PermissionRoute>
                }
              />
              {/* <Route
              path="/super-admin/billing"
              element={
                isSuperAdmin() || isAdmin() ? (
                  <Billing />
                ) : (
                  <Navigate to="/403" replace />
                )
              }
            /> */}
              <Route
                path="/super-admin/settings"
                element={<Navigate to="/superadmin/settings" replace />}
              />
              <Route
                path="/superadmin/settings"
                element={
                  <RoleRoute allowedRoles={[ROLES.SUPER_ADMIN]}>
                    <SuperAdminSettingsWorkspace />
                  </RoleRoute>
                }
              />
              <Route
                path="/super-admin/search"
                element={
                  <RoleRoute allowedRoles={[ROLES.SUPER_ADMIN]}>
                    <SuperAdminSearch />
                  </RoleRoute>
                }
              />
              {/* --- old: legacy Admin Management route, replaced by Organizations ---
            <Route
              path="/admin-management"
              element={
                <PermissionRoute module="Admin Management">
                  <SuperAdminClients />
                </PermissionRoute>
              }
            />
            */}
              <Route
                path="/subscription-management"
                element={
                  <PermissionRoute module="Subscription Management">
                    <Subscriptions />
                  </PermissionRoute>
                }
              />
              <Route
                path="/permissions"
                element={
                  <PermissionRoute module="Permissions">
                    <SuperAdminPermissions />
                  </PermissionRoute>
                }
              />
              <Route
                path="/super-admin/*"
                element={<Navigate to="/super-admin/dashboard" replace />}
              />

              {/* EMPLOYEES */}
              <Route
                path="/employees"
                element={
                  <PermissionRoute module="Employees">
                    <EmployeeList />
                  </PermissionRoute>
                }
              />

              <Route
                path="/employee-permissions/:id/:roleName"
                element={
                  <PermissionRoute module="Screen Permissions">
                    <ScreenPermissions />
                  </PermissionRoute>
                }
              />

              {/* ADD EMPLOYEE ROUTES */}
              <Route
                path="/add-employee"
                element={
                  hasRole(ROLES.USER, ROLES.EMPLOYEE) ? (
                    <AddEmployee />
                  ) : (
                    <PermissionRoute module="Add Employee">
                      <AddEmployee />
                    </PermissionRoute>
                  )
                }
              />

              {/* VIEW / EDIT EMPLOYEE FULL DETAIL */}
              <Route
                path="/add-employee/:id"
                element={
                  <PermissionRoute module="Add Employee">
                    <AddEmployee />
                  </PermissionRoute>
                }
              />

              <Route
                path="/departments"
                element={
                  <PermissionRoute module="Departments">
                    <Departments />
                  </PermissionRoute>
                }
              />

              {/* COMPANY */}
              <Route
                path="/company"
                element={
                  <PermissionRoute module="Company Details">
                    <CompanyDetails />
                  </PermissionRoute>
                }
              />

              <Route
                path="/projects"
                element={
                  <PermissionRoute module="Projects">
                    <Projects />
                  </PermissionRoute>
                }
              />

              <Route
                path="/admin/onboarding"
                element={
                  <PermissionRoute module="Onboarding List">
                    <AdminOnboardingList />
                  </PermissionRoute>
                }
              />

              <Route
                path="/admin/onboarding/:onboardingId"
                element={
                  <PermissionRoute module="Onboarding List">
                    <AdminOnboardingDetails />
                  </PermissionRoute>
                }
              />

              <Route
                path="/roles/:roleName"
                element={
                  <PermissionRoute module="Screen Permissions">
                    <ScreenPermissions />
                  </PermissionRoute>
                }
              />

              <Route
                path="/projects/:projectId"
                element={
                  <PermissionRoute module="Projects">
                    <ProjectDetails />
                  </PermissionRoute>
                }
              />

              <Route
                path="/holidays"
                element={
                  <PermissionRoute module="Holidays">
                    <Holidays />
                  </PermissionRoute>
                }
              />

              <Route
                path="/user-holidays"
                element={
                  <PermissionRoute module="User Holidays">
                    <UserHolidays />
                  </PermissionRoute>
                }
              />

              {/* MASTERS */}
              <Route
                path="/roles"
                element={
                  <PermissionRoute module="Roles">
                    <Roles />
                  </PermissionRoute>
                }
              />

              <Route
                path="/assets"
                element={
                  <PermissionRoute module="Assets">
                    <Assets />
                  </PermissionRoute>
                }
              />

              <Route
                path="/clients"
                element={
                  <PermissionRoute module="Clients">
                    <Clients />
                  </PermissionRoute>
                }
              />

              {/* ATTENDANCE */}
              <Route
                path="/attendance"
                element={
                  <PermissionRoute module="Attendance">
                    <Attendance />
                  </PermissionRoute>
                }
              />

              <Route
                path="/user-attendance"
                element={
                  <PermissionRoute module="User Attendance">
                    <UserAttendance />
                  </PermissionRoute>
                }
              />

              {/* TEAMS */}
              <Route
                path="/teams"
                element={
                  <PermissionRoute module="Teams">
                    <Teams />
                  </PermissionRoute>
                }
              />
              <Route
                path="/teams/:teamId"
                element={
                  <PermissionRoute module="Teams">
                    <TeamDetails />
                  </PermissionRoute>
                }
              />
              <Route
                path="/my-team"
                element={<MyTeam />}
              />

              {/* LEAVE */}
              <Route
                path="/leave-management"
                element={
                  <PermissionRoute module="Leave Management">
                    <LeaveManagement />
                  </PermissionRoute>
                }
              />

              <Route
                path="/user-leave-management"
                element={
                  <PermissionRoute module="User Leave Management">
                    <UserLeaveManagement />
                  </PermissionRoute>
                }
              />

              {/* TICKETS */}
              <Route
                path="/admin/tickets"
                element={
                  <PermissionRoute module="All Tickets">
                    <TicketManagement />
                  </PermissionRoute>
                }
              />

              <Route
                path="/admin/tickets/:ticketId"
                element={
                  <PermissionRoute module="All Tickets">
                    <TicketDetails />
                  </PermissionRoute>
                }
              />

              <Route
                path="/admin/tickets/edit/:ticketId"
                element={
                  <PermissionRoute module="All Tickets">
                    <EditTicket />
                  </PermissionRoute>
                }
              />

              <Route
                path="/employee/my-tickets"
                element={
                  <PermissionRoute module="My Tickets">
                    <MyTickets />
                  </PermissionRoute>
                }
              />

              <Route
                path="/employee/my-tickets/:ticketId"
                element={
                  <PermissionRoute module="My Tickets">
                    <MyTickets />
                  </PermissionRoute>
                }
              />

              <Route
                path="/employee/my-tickets/edit/:ticketId"
                element={
                  <PermissionRoute module="My Tickets">
                    <EditTicket />
                  </PermissionRoute>
                }
              />

              {/* PAYROLL */}
              <Route
                path="/payroll"
                element={
                  <PermissionRoute module="Payroll">
                    <Payroll />
                  </PermissionRoute>
                }
              />

              <Route
                path="/user-payslip"
                element={
                  <PermissionRoute module="User Payslip">
                    <UserPayslip />
                  </PermissionRoute>
                }
              />

              <Route
                path="/performance"
                element={
                  <PermissionRoute module="Performance">
                    <Performance />
                  </PermissionRoute>
                }
              />
              <Route path="/apply-resignation" element={<PermissionRoute module="My Resignation"><ApplyResignation /></PermissionRoute>} />
              <Route path="/resignations" element={<PermissionRoute module="EmployeeExit"><ResignationManagement /></PermissionRoute>} />
              <Route path="/resignations/:id" element={<ResignationDetailsRoute />} />
              <Route path="/clearances/pending" element={<PermissionRoute module="Employee Clearance"><PendingClearances /></PermissionRoute>} />
              <Route path="/clearances/completed" element={<PermissionRoute module="Employee Clearance"><CompletedClearances /></PermissionRoute>} />
              <Route path="/exit-interviews" element={<PermissionRoute module="Exit Interview"><ExitInterviews /></PermissionRoute>} />
              <Route path="/exit-interviews/:id" element={<PermissionRoute module="Exit Interview"><ExitInterviewDetails /></PermissionRoute>} />
              <Route path="/settlements" element={<PermissionRoute module={EMPLOYEE_EXIT_MODULE}><Settlements /></PermissionRoute>} />
              <Route path="/settlements/:id" element={isEmployee() ? <PermissionRoute module="My Resignation"><SettlementDetails /></PermissionRoute> : <PermissionRoute module={EMPLOYEE_EXIT_MODULE}><SettlementDetails /></PermissionRoute>} />

              {/* OTHER */}
              <Route
                path="/notifications"
                element={
                  <PermissionRoute module="Notifications">
                    <Notifications />
                  </PermissionRoute>
                }
              />

              <Route
                path="/user-notifications"
                element={
                  <PermissionRoute module="User Notifications">
                    <UserNotifications />
                  </PermissionRoute>
                }
              />

              <Route
                path="/offer-letters"
                element={
                  <PermissionRoute module="Offer Letters">
                    <OfferLetters />
                  </PermissionRoute>
                }
              />

              <Route
                path="/reports"
                element={
                  <PermissionRoute module="Reports">
                    <Reports />
                  </PermissionRoute>
                }
              />

              <Route
                path="/audit-logs"
                element={
                  <RoleRoute allowedRoles={[ROLES.ADMIN]}>
                    <PermissionRoute module="Audit Logs">
                      <AuditLogs />
                    </PermissionRoute>
                  </RoleRoute>
                }
              />

              <Route
                path="/settings"
                element={
                  <AdminSettingsRoute>
                    <SettingsPage />
                  </AdminSettingsRoute>
                }
              />
              <Route
                path="/settings/resignation"
                element={
                  <AdminSettingsRoute>
                    <HrmsSettingsPage moduleKey="resignation" />
                  </AdminSettingsRoute>
                }
              />
              <Route
                path="/settings/employee-clearance"
                element={
                  <AdminSettingsRoute>
                    <HrmsSettingsPage moduleKey="employeeClearance" />
                  </AdminSettingsRoute>
                }
              />
              <Route
                path="/settings/exit-interview"
                element={
                  <AdminSettingsRoute>
                    <HrmsSettingsPage moduleKey="exitInterview" />
                  </AdminSettingsRoute>
                }
              />
              <Route
                path="/settings/full-final-settlement"
                element={
                  <AdminSettingsRoute>
                    <HrmsSettingsPage moduleKey="fullFinalSettlement" />
                  </AdminSettingsRoute>
                }
              />
              <Route
                path="/settings/shift"
                element={
                  <AdminSettingsRoute>
                    <HrmsSettingsPage shiftMode />
                  </AdminSettingsRoute>
                }
              />
              <Route
                path="/settings/templates"
                element={
                  <AdminSettingsRoute>
                    <TemplateSettingsPage />
                  </AdminSettingsRoute>
                }
              />
              <Route
                path="/logistics/expenses"
                element={
                  <LogisticsGuardedRoute moduleId={1010} moduleName="Expenses & Settlements">
                    <ExpensesSettlementsPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/reports"
                element={
                  <LogisticsGuardedRoute moduleId={1013} moduleName="Logistics Reports">
                    <LogisticsReportsPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/dashboard"
                element={
                  <LogisticsGuardedRoute moduleId={1001} moduleName="Logistics Dashboard">
                    <LogisticsDashboardPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/billing"
                element={
                  <LogisticsGuardedRoute moduleId={1011} moduleName="Freight & Billing">
                    <FreightBillingPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/masters"
                element={
                  <LogisticsGuardedRoute moduleId={1002} moduleName="Logistics Masters">
                    <LogisticsMastersPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/fleet"
                element={
                  <LogisticsGuardedRoute moduleId={1003} moduleName="Fleet Management">
                    <FleetManagementPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/drivers"
                element={
                  <LogisticsGuardedRoute moduleId={1004} moduleName="Driver Management">
                    <DriverManagementPage />
                  </LogisticsGuardedRoute>
                }
              />
              {/* Step 1: Bookings & Bulk Import Batches (/api/logistics/bookings & /bulk-import/batches) */}
              <Route
                path="/logistics/bookings"
                element={
                  <LogisticsGuardedRoute moduleId={1005} moduleName="Booking Management">
                    <BookingManagementPage />
                  </LogisticsGuardedRoute>
                }
              />
              {/* Step 2: Consignments & Lorry Receipt PDF (/api/logistics/consignments & /{id}/lr-pdf) */}
              <Route
                path="/logistics/consignments"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1005}
                    moduleName="Booking Management"
                    alternateModuleIds={[1004]}
                    alternateModuleNames={["Consignments & LR", "LogisticsShipments"]}
                  >
                    <ConsignmentsPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/dispatch"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1006}
                    moduleName="Dispatch & Trips"
                    alternateModuleIds={[1003]}
                    alternateModuleNames={["LogisticsDispatch"]}
                  >
                    <DispatchPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/tracking"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1007}
                    moduleName="Live Tracking"
                    alternateModuleNames={["LogisticsDrivers"]}
                  >
                    <LiveTrackingPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/driver-app"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1008}
                    moduleName="Driver Mobile App"
                    alternateModuleNames={["LogisticsDrivers"]}
                  >
                    <DriverMobileAppPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/pod-sync"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1008}
                    moduleName="Driver Mobile App"
                    alternateModuleIds={[1011, 1007]}
                    alternateModuleNames={["POD & Offline Sync", "LogisticsDeliveryProof", "LogisticsDrivers"]}
                  >
                    <PodSyncPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/ems-tickets"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1008}
                    moduleName="Driver Mobile App"
                    alternateModuleIds={[1011]}
                    alternateModuleNames={["Exceptions & EMS Tickets", "LogisticsDeliveryProof"]}
                  >
                    <EmsTicketsPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/warehouse"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1009}
                    moduleName="Warehouse Management"
                    alternateModuleNames={["Warehouse Inbound", "LogisticsWarehouse"]}
                  >
                    <Navigate to="/logistics/warehouse/inbound" replace />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/warehouse/inbound"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1009}
                    moduleName="Warehouse Management"
                    alternateModuleNames={["Warehouse Inbound", "LogisticsWarehouse"]}
                  >
                    <WarehouseInboundPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/warehouse/outbound"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1009}
                    moduleName="Warehouse Management"
                    alternateModuleIds={[1010]}
                    alternateModuleNames={["Outbound & Inventory", "LogisticsWarehouse", "LogisticsInventory"]}
                  >
                    <WarehouseOutboundPage />
                  </LogisticsGuardedRoute>
                }
              />
              {/* Step 2 of Reports: Documents & Contracts (GET /api/logistics/documents/lr/{consignmentId} & /trip-sheet/{tripId}) */}
              <Route
                path="/logistics/documents"
                element={
                  <LogisticsGuardedRoute
                    moduleId={1013}
                    moduleName="Logistics Reports"
                    alternateModuleIds={[1003, 1004, 1009, 1010]}
                    alternateModuleNames={["Documents & Contracts"]}
                  >
                    <DocumentsContractsPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/compliance"
                element={
                  <LogisticsGuardedRoute moduleId={1012} moduleName="Compliance & Safety">
                    <ComplianceManagementPage />
                  </LogisticsGuardedRoute>
                }
              />
              <Route
                path="/logistics/settings"
                element={
                  <LogisticsGuardedRoute moduleId={1014} moduleName="Logistics Settings">
                    <LogisticsSettingsPage />
                  </LogisticsGuardedRoute>
                }
              />
              {LOGISTICS_ROUTE_MODULES.filter((route) => ![1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012, 1013, 1014].includes(route.moduleId)).map((route) => (
                <Route
                  key={route.path}
                  path={route.path}
                  element={
                    <LogisticsGuardedRoute
                      moduleId={route.moduleId}
                      moduleName={route.moduleName}
                    >
                      <LogisticsModulePage
                        moduleId={route.moduleId}
                        moduleName={route.moduleName}
                        description={route.description}
                      />
                    </LogisticsGuardedRoute>
                  }
                />
              ))}
              <Route
                path="/logistics/*"
                element={
                  <LogisticsGuardedRoute moduleId={1001} moduleName="Logistics Dashboard">
                    <LogisticsModulePage
                      moduleId={1001}
                      moduleName="Logistics Workspace"
                      description="Requested Logistics path did not match a sub-route; showing workspace navigation inside layout."
                    />
                  </LogisticsGuardedRoute>
                }
              />
            </Route>

          </Routes>
        </Suspense>
      </>
  );
}

export default App;
