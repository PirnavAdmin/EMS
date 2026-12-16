// import React, { useEffect, useMemo, useRef, useState } from "react";
// import {
//   FaTachometerAlt,
//   FaUsers,
//   FaList,
//   FaChevronDown,
//   FaBuilding,
//   FaCalendarAlt,
//   FaShieldAlt,
//   FaLaptop,
//   FaCalendarMinus,
//   FaBell,
//   FaFileSignature,
//   FaChartBar,
//   FaMoneyBillWave,
//   FaProjectDiagram,
//   FaUserTie,
//   FaCog,
//   FaTicketAlt,
//   FaCreditCard,
//   FaHeadset,
//   FaChartLine
// } from
//   "react-icons/fa";
// import { NavLink, useLocation } from "react-router-dom";
// import "./Sidebar.css";
// import pirnavLogo from "../assets/pirnav5.png";
// import { useBrandingLogo } from "../utils/brandingLogo";
// import { getStoredPermissions } from "../utils/authStorage";
// import { getUserRole, hasModulePermission, hasRole, isAdmin, isOnboardingUser, isSuperAdmin } from "../utils/authorization";

// const SUPER_ADMIN_EXPANDABLE_MENUS = [];

// const SUPER_ADMIN_STATIC_MENUS = [
//   {
//     to: "/super-admin/dashboard",
//     icon: FaTachometerAlt,
//     label: "Dashboard"
//   },
//   // --- old: Admin Management, replaced by Organizations ---
//   // {
//   //   to: "/super-admin/administration/admins",
//   //   icon: FaUsers,
//   //   label: "Admin Management"
//   // },
//   {
//     to: "/super-admin/administration/organizations",
//     icon: FaBuilding,
//     label: "Organizations"
//   },
//   {
//     to: "/super-admin/administration/subscriptions",
//     icon: FaCreditCard,
//     label: "Subscription Management"
//   },
//   {
//     to: "/super-admin/administration/permissions",
//     icon: FaShieldAlt,
//     label: "Permissions"
//   },
//   // {
//   //   to: "/super-admin/billing",
//   //   icon: FaMoneyBillWave,
//   //   label: "Billing"
//   // },
//   {
//     to: "/superadmin/settings",
//     icon: FaCog,
//     label: "Settings"
//   }
// ];

// const EXPANDABLE_MENUS = [
//   {
//     key: "employees",
//     label: "Employees",
//     icon: FaUsers,
//     items: [
//       {
//         to: "/employees",
//         icon: FaList,
//         label: "Employee List",
//         permission: "Employees"
//       },
//       {
//         to: "/admin/onboarding",
//         icon: FaUserTie,
//         label: "Onboarding List",
//         permission: "Onboarding List"
//       },
//       {
//         to: "/add-employee",
//         icon: FaUsers,
//         label: "Add Details",
//         permission: "Add Employee"
//       }]

//   },
//   {
//     key: "company",
//     label: "Company",
//     icon: FaBuilding,
//     items: [
//       {
//         to: "/company",
//         icon: FaBuilding,
//         label: "Company Details",
//         permission: "Company Details"
//       },
//       {
//         to: "/projects",
//         icon: FaList,
//         label: "Projects",
//         permission: "Projects"
//       },
//       {
//         to: "/holidays",
//         icon: FaCalendarAlt,
//         label: "Holidays",
//         permission: "Holidays"
//       }]

//   },
//   {
//     key: "masters",
//     label: "Masters",
//     icon: FaShieldAlt,
//     items: [
//       {
//         to: "/roles",
//         icon: FaShieldAlt,
//         label: "Roles",
//         permission: "Roles"
//       },
//       {
//         to: "/assets",
//         icon: FaLaptop,
//         label: "Assets",
//         permission: "Assets"
//       },
//       {
//         to: "/clients",
//         icon: FaUserTie,
//         label: "Clients",
//         permission: "Clients"
//       },
//       {
//         to: "/departments",
//         icon: FaBuilding,
//         label: "Departments",
//         permission: "Departments"
//       }]

//   },
//   {
//     key: "tickets",
//     label: "Ticket Management",
//     labelByRole: {
//       user: "My Tickets",
//       employee: "My Tickets"
//     },
//     icon: FaTicketAlt,
//     items: [
//       {
//         to: "/admin/tickets",
//         icon: FaList,
//         label: "All Tickets",
//         permission: "All Tickets"
//       },
//       {
//         to: "/employee/my-tickets",
//         icon: FaList,
//         label: "My Tickets",
//         permission: "My Tickets"
//       }]

//   },
//   {
//     key: "settings",
//     label: "Settings",
//     icon: FaCog,
//     adminOnly: true,
//     hidden: true,
//     items: [
//       { to: "/settings", icon: FaCog, label: "General Settings", adminOnly: true },
//       { to: "/settings/resignation", icon: FaFileSignature, label: "Resignation", adminOnly: true },
//       { to: "/settings/employee-clearance", icon: FaShieldAlt, label: "Employee Clearance", adminOnly: true },
//       { to: "/settings/exit-interview", icon: FaUserTie, label: "Exit Interview", adminOnly: true },
//       { to: "/settings/full-final-settlement", icon: FaMoneyBillWave, label: "Full Final Settlement", adminOnly: true },
//       { to: "/settings/shift", icon: FaCalendarAlt, label: "Shift Settings", adminOnly: true },
//       { to: "/settings/templates", icon: FaFileSignature, label: "Templates", adminOnly: true }]

//   }];

// const EXPANDABLE_MENU_PATHS = EXPANDABLE_MENUS.reduce((acc, menu) => {
//   acc[menu.key] = menu.items.map((item) => item.to);
//   return acc;
// }, SUPER_ADMIN_EXPANDABLE_MENUS.reduce((acc, menu) => {
//   acc[menu.key] = menu.items.map((item) => item.to);
//   return acc;
// }, {}));

// const pathMatchesMenu = (pathname, menuKey) => {
//   const menuPaths = EXPANDABLE_MENU_PATHS[menuKey] || [];

//   return menuPaths.some((path) => {
//     if (pathname === path) {
//       return true;
//     }

//     return path === "/add-employee" && pathname.startsWith("/add-employee/");
//   });
// };

// const STATIC_MENUS_BEFORE_DROPDOWNS = [
//   {
//     getTo: (roleName) => roleName === "admin" ? "/dashboard" : "/user-dashboard",
//     icon: FaTachometerAlt,
//     label: "Dashboard"
//   },
//   {
//     to: "/user-holidays",
//     icon: FaCalendarAlt,
//     label: "My Holidays",
//     permission: "User Holidays"
//   }];

// const STATIC_MENUS_AFTER_DROPDOWNS = [
//   { to: "/apply-resignation", icon: FaFileSignature, label: "My Resignation", permission: "My Resignation" },
//   { to: "/resignations", icon: FaFileSignature, label: "Employee Exit", permission: "EmployeeExit" },
//   { to: "/clearances/pending", icon: FaShieldAlt, label: "Pending Clearances", permission: "Employee Clearance" },
//   { to: "/clearances/completed", icon: FaShieldAlt, label: "Completed Clearances", permission: "Employee Clearance" },
//   { to: "/exit-interviews", icon: FaFileSignature, label: "Exit Interviews", permission: "Exit Interview" },
//   { to: "/settlements", icon: FaMoneyBillWave, label: "Full & Final Settlements", permission: "Full & Final Settlement" },
//   {
//     to: "/payroll",
//     icon: FaMoneyBillWave,
//     label: "Payroll",
//     permission: "Payroll"
//   },
//   {
//     to: "/user-payslip",
//     icon: FaMoneyBillWave,
//     label: "Payslip",
//     permission: "User Payslip"
//   },
//   {
//     to: "/reports",
//     icon: FaChartBar,
//     label: "Reports",
//     permission: "Reports"
//   },
//   {
//     to: "/performance",
//     icon: FaChartLine,
//     label: "Performance",
//     permission: "Performance"
//   },
//   {
//     to: "/offer-letters",
//     icon: FaFileSignature,
//     label: "Employee Letters",
//     permission: "Offer Letters"
//   },
//   {
//     to: "/attendance",
//     icon: FaCalendarAlt,
//     label: "Attendance",
//     permission: "Attendance"
//   },
//   {
//     to: "/user-attendance",
//     icon: FaCalendarAlt,
//     label: "My Attendance",
//     permission: "User Attendance"
//   },
//   {
//     to: "/teams",
//     icon: FaProjectDiagram,
//     label: "Teams",
//     permission: "Teams"
//   },
//   {
//     to: "/my-team",
//     icon: FaProjectDiagram,
//     label: "My Teams",
//     permission: "My Teams",
//   },
//   {
//     to: "/leave-management",
//     icon: FaCalendarMinus,
//     label: "Leave",
//     permission: "Leave Management"
//   },
//   {
//     to: "/user-leave-management",
//     icon: FaCalendarMinus,
//     label: "Employee Leave",
//     permission: "User Leave Management"
//   },
//   {
//     to: "/notifications",
//     icon: FaBell,
//     label: "Notifications",
//     permission: "Notifications"
//   },
//   {
//     to: "/user-notifications",
//     icon: FaBell,
//     label: "My Notifications",
//     permission: "User Notifications"
//   },
//   {
//     to: "/settings",
//     icon: FaCog,
//     label: "Settings",
//     adminOnly: true
//   },
//   // {
//   //   to: "/super-admin/billing",
//   //   icon: FaMoneyBillWave,
//   //   label: "Billing",
//   //   adminOnly: true
//   // }
// ];

// const getMenuKeyFromPath = (pathname) =>
//   Object.entries(EXPANDABLE_MENU_PATHS).find(([, paths]) =>
//     paths.some((path) =>
//       pathname === path ||
//       path === "/add-employee" && pathname.startsWith("/add-employee/")
//     )
//   )?.[0] || null;

// const getMenuLinkClassName = ({ isActive }) =>
//   `menu-item ${isActive ? "active" : ""}`;

// const getSubmenuLinkClassName = ({ isActive }) =>
//   `submenu-item ${isActive ? "active" : ""}`;

// const hasPermission = (module) => hasModulePermission(module);

// const getPermissionRecordId = (permission = {}) =>
//   String(
//     permission.permissionId ??
//     permission.PermissionId ??
//     permission.id ??
//     permission.Id ??
//     "")
//     .trim();

// const isSidebarPermissionVisible = (item, permissions = []) => {
//   const moduleVisible = !item.permission || hasPermission(item.permission);
//   const requiredPermissionId = item.permissionId ?? null;

//   if (requiredPermissionId === null || requiredPermissionId === undefined) {
//     return moduleVisible;
//   }

//   const permissionIdVisible = Array.isArray(permissions)
//     ? permissions.some((permission) => {
//       if (getPermissionRecordId(permission) !== String(requiredPermissionId)) {
//         return false;
//       }

//       const canAccess =
//         permission.canAccess ??
//         permission.CanAccess ??
//         permission.canView ??
//         permission.CanView ??
//         true;

//       return canAccess === true;
//     })
//     : false;

//   return moduleVisible && permissionIdVisible;
// };

// function SidebarLink({ to, icon, label, compact, onClick }) {
//   return (
//     <NavLink
//       to={to}
//       className={getMenuLinkClassName}
//       onClick={onClick}
//       data-title={label}
//       data-nav-target={to}
//       title={compact ? label : undefined}>


//       <span className="menu-item-icon">{React.createElement(icon)}</span>

//       <span className="menu-item-label">{label}</span>

//     </NavLink>);

// }

// function SubmenuLink({ to, icon, label, onClick }) {
//   return (
//     <NavLink
//       to={to}
//       className={getSubmenuLinkClassName}
//       onClick={onClick}
//       data-title={label}
//       data-nav-target={to}>


//       <span className="submenu-item-icon">{React.createElement(icon)}</span>

//       <span className="submenu-item-label">{label}</span>

//     </NavLink>);

// }

// function Sidebar({
//   collapsed,
//   isMobileLayout = false,
//   isMobileSidebarOpen = false,
//   onNavigate
// }) {
//   const location = useLocation();
//   const roleName = getUserRole();
//   const loadedPermissions = getStoredPermissions(roleName);
//   const superAdminUser = isSuperAdmin();
//   const { logoSrc: resolvedLogo, isLoading } =
//     useBrandingLogo("sidebarLogo");

//   const logoSrc = resolvedLogo || (isLoading ? "" : pirnavLogo);
//   const isCompact = collapsed;
//   const routeMenu = isCompact ? null : getMenuKeyFromPath(location.pathname);
//   const [menuState, setMenuState] = useState(() => ({
//     active: routeMenu,
//     interactionPath: location.pathname
//   }));
//   const [submenuDirections, setSubmenuDirections] = useState({});
//   const menuButtonRefs = useRef({});
//   const submenuRefs = useRef({});
//   const activeMenu = isCompact ?
//     null :
//     menuState.interactionPath === location.pathname ?
//       menuState.active :
//       routeMenu;

//   useEffect(() => {
//     const permissionControlledItems = [
//       ...STATIC_MENUS_BEFORE_DROPDOWNS,
//       ...STATIC_MENUS_AFTER_DROPDOWNS,
//       ...EXPANDABLE_MENUS.flatMap((menu) => menu.items)
//     ].filter((item) => item.permission || item.permissionId !== undefined);

//     console.log("SIDEBAR LOGGED-IN ROLE", roleName);
//     console.log("SIDEBAR LOADED PERMISSIONS", loadedPermissions);

//     permissionControlledItems.forEach((item) => {
//       const visible = isSidebarPermissionVisible(item, loadedPermissions);

//       console.log("SIDEBAR ITEM VISIBILITY", {
//         label: item.label,
//         permission: item.permission ?? null,
//         permissionId: item.permissionId ?? null,
//         visible
//       });
//     });
//   }, [loadedPermissions, roleName, location.pathname]);

//   const setMenuButtonRef = (menuKey) => (node) => {
//     if (node) {
//       menuButtonRefs.current[menuKey] = node;
//       return;
//     }

//     delete menuButtonRefs.current[menuKey];
//   };

//   const setSubmenuRef = (menuKey) => (node) => {
//     if (node) {
//       submenuRefs.current[menuKey] = node;
//       return;
//     }

//     delete submenuRefs.current[menuKey];
//   };

//   const measureSubmenuDirection = (menuKey) => {
//     if (typeof window === "undefined") {
//       return "down";
//     }

//     const button = menuButtonRefs.current[menuKey];
//     const submenu = submenuRefs.current[menuKey];

//     if (!button || !submenu) {
//       return "down";
//     }

//     const rect = button.getBoundingClientRect();
//     const submenuHeight =
//       submenu.scrollHeight || submenu.offsetHeight || 0;
//     const spaceBelow = window.innerHeight - rect.bottom;
//     const spaceAbove = rect.top;
//     const buffer = 16;

//     if (spaceBelow >= submenuHeight + buffer) {
//       return "down";
//     }

//     if (spaceAbove >= submenuHeight + buffer) {
//       return "up";
//     }

//     return spaceAbove > spaceBelow ? "up" : "down";
//   };

//   const syncSubmenuDirection = (menuKey) => {
//     const nextDirection = measureSubmenuDirection(menuKey);

//     setSubmenuDirections((prev) => ({
//       ...prev,
//       [menuKey]: nextDirection
//     }));

//     return nextDirection;
//   };

//   useEffect(() => {
//     if (isCompact || !menuState.active) {
//       return undefined;
//     }

//     const updateDirection = () => {
//       const nextDirection = measureSubmenuDirection(menuState.active);

//       setSubmenuDirections((prev) => ({
//         ...prev,
//         [menuState.active]: nextDirection
//       }));
//     };

//     updateDirection();
//     window.addEventListener("resize", updateDirection);
//     window.addEventListener("orientationchange", updateDirection);

//     return () => {
//       window.removeEventListener("resize", updateDirection);
//       window.removeEventListener("orientationchange", updateDirection);
//     };
//   }, [isCompact, menuState.active]);

//   const toggleMenu = (menuKey) => {
//     if (isCompact) {
//       return;
//     }

//     if (activeMenu === menuKey) {
//       setMenuState({
//         active: null,
//         interactionPath: location.pathname
//       });
//       return;
//     }

//     syncSubmenuDirection(menuKey);

//     setMenuState({
//       active: menuKey,
//       interactionPath: location.pathname
//     });
//   };

//   const closeMenus = () => {
//     setMenuState({
//       active: null,
//       interactionPath: location.pathname
//     });
//   };

//   const handleLinkClick = () => {
//     closeMenus();
//     onNavigate?.();
//   };

//   const isMenuExpanded = (menuKey) => !isCompact && activeMenu === menuKey;
//   const isMenuActive = (menuKey) =>
//     pathMatchesMenu(location.pathname, menuKey) || isMenuExpanded(menuKey);

//   const renderStaticMenu = (item) => {

//     // Hide user menus for admin
//     const adminHiddenMenus = [
//       "Add Details",
//       "My Holidays",
//       "Employee Leave",
//       "My Attendance",
//       "Payslip",
//       "My Notifications",
//       "My Teams",
//       "My Resignation"];

//     if (item.hidden) {
//       return null;
//     }

//     if (item.adminOnly && !isAdmin()) {
//       return null;
//     }

//     if (item.userOnly && (isAdmin() || isSuperAdmin())) {
//       return null;
//     }

//     if (isAdmin() && adminHiddenMenus.includes(item.label)) {
//       return null;
//     }

//     if (item.permission && !(item.employeeAccessible && hasRole("employee", "user", "manager")) && !hasPermission(item.permission)) {
//       return null;
//     }

//     const targetPath =
//       typeof item.getTo === "function" ? item.getTo(roleName) : item.to;

//     if (!(item.employeeAccessible && hasRole("employee", "user", "manager")) && !isSidebarPermissionVisible(item, loadedPermissions)) {
//       return null;
//     }

//     return (
//       <SidebarLink
//         key={item.label}
//         to={targetPath}
//         icon={item.icon}
//         label={item.label}
//         compact={isCompact}
//         onClick={handleLinkClick} />);

//   };

//   const renderExpandableMenu = (menu) => {
//     if (menu.hidden) {
//       return null;
//     }

//     const visibleItems = menu.items.filter((item) => {
//       if ((menu.adminOnly || item.adminOnly) && !isAdmin()) {
//         return false;
//       }

//       // Hide Add Details for Admin
//       if (isAdmin() && item.label === "Add Details") {
//         return false;
//       }

//       // Hide My Tickets for Admin
//       if (isAdmin() && item.label === "My Tickets") {
//         return false;
//       }

//       // Hide All Tickets for Employee/User
//       if (hasRole("employee", "user") && item.label === "All Tickets") {
//         return false;
//       }

//       return isSidebarPermissionVisible(item, loadedPermissions);
//     });

//     if (visibleItems.length === 0) {
//       return null;
//     }

//     const submenuDirection = submenuDirections[menu.key] || "down";

//     if (
//       menu.key === "tickets" &&
//       hasRole("user", "employee") &&
//       visibleItems.length === 1) {
//       const item = visibleItems[0];

//       return (
//         <SidebarLink
//           key={menu.key}
//           to={item.to}
//           icon={menu.icon}
//           label={item.label}
//           compact={isCompact}
//           onClick={handleLinkClick} />);

//     }

//     return (
//       <div
//         className={`menu-section ${submenuDirection === "up" ?
//           "submenu-open-up" :
//           "submenu-open-down"}`
//         }
//         key={menu.key}>


//         <button
//           type="button"
//           className={`menu-item menu-toggle ${isMenuActive(menu.key) ? "active" : ""}`
//           }
//           ref={setMenuButtonRef(menu.key)}
//           onClick={() => toggleMenu(menu.key)}
//           data-title={menu.label}
//           aria-expanded={isMenuExpanded(menu.key)}
//           title={isCompact ? menu.label : undefined}>


//           <span className="menu-item-icon">{React.createElement(menu.icon)}</span>



//           <span className="menu-item-label">

//             {menu.labelByRole?.[roleName] || menu.label}

//           </span>

//           <span className="menu-arrow-wrap">

//             <FaChevronDown
//               className={`menu-arrow ${isMenuExpanded(menu.key) ? "rotated" : ""}`
//               } />


//           </span>

//         </button>



//         {!isCompact &&
//           <div
//             ref={setSubmenuRef(menu.key)}
//             className={`submenu-shell ${isMenuExpanded(menu.key) ? "open" : ""}`}>


//             <div className="submenu">

//               {visibleItems.map((item) =>
//                 <SubmenuLink
//                   key={item.to}
//                   to={item.to}
//                   icon={item.icon}
//                   label={item.label}
//                   onClick={handleLinkClick} />

//               )}

//             </div>

//           </div>
//         }

//       </div>);

//   };

//   const renderSuperAdminMenu = () =>
//     <>

//       <SidebarLink
//         to="/super-admin/dashboard"
//         icon={FaTachometerAlt}
//         label="Dashboard"
//         compact={isCompact}
//         onClick={handleLinkClick} />


//       {SUPER_ADMIN_EXPANDABLE_MENUS.map(renderExpandableMenu)}

//       {SUPER_ADMIN_STATIC_MENUS.filter((item) => item.label !== "Dashboard").map((item) =>
//         <SidebarLink
//           key={item.label}
//           to={item.to}
//           icon={item.icon}
//           label={item.label}
//           compact={isCompact}
//           onClick={handleLinkClick} />

//       )}

//     </>;

//   return (
//     <>
//       <aside
//         className={`sidebar ${isCompact ? "collapsed" : ""} ${isMobileLayout ? "mobile-drawer" : ""} ${isMobileSidebarOpen ? "is-mobile-open" : ""}`}>

//         <div className="logo">
//           {logoSrc && (
//             <img
//               src={logoSrc}
//               alt="Company logo"
//               className="sidebar-logo-img"
//               onError={(event) => {
//                 event.currentTarget.onerror = null;
//                 event.currentTarget.src = pirnavLogo;
//               }}
//             />
//           )}

//         </div>


//         <nav className="menu">

//           {isOnboardingUser() ?
//             <>

//               <SidebarLink
//                 to="/onboarding/details"
//                 icon={FaUsers}
//                 label="Add Details"
//                 compact={isCompact}
//                 onClick={handleLinkClick} />


//             </> :
//             superAdminUser ?
//               renderSuperAdminMenu() :

//               <>

//                 {STATIC_MENUS_BEFORE_DROPDOWNS.map(renderStaticMenu)}

//                 {EXPANDABLE_MENUS.map(renderExpandableMenu)}

//                 {STATIC_MENUS_AFTER_DROPDOWNS.map(renderStaticMenu)}

//               </>
//           }

//         </nav>

//       </aside>

//     </>);

// }

// export default Sidebar;
import React, { useEffect, useMemo, useRef, useState } from "react";
import {
  FaTachometerAlt,
  FaUsers,
  FaList,
  FaChevronDown,
  FaBuilding,
  FaCalendarAlt,
  FaShieldAlt,
  FaLaptop,
  FaCalendarMinus,
  FaBell,
  FaFileSignature,
  FaChartBar,
  FaMoneyBillWave,
  FaProjectDiagram,
  FaUserTie,
  FaCog,
  FaTicketAlt,
  FaCreditCard,
  FaHeadset,
  FaChartLine,
  FaEnvelopeOpenText,
  FaHistory,
  FaTruck,
  FaBoxOpen,
  FaRoute,
  FaWarehouse,
  FaClipboardCheck,
} from
  "react-icons/fa";
import { NavLink, useLocation } from "react-router-dom";
import "./Sidebar.css";
import pirnavLogo from "../assets/pirnav5.png";
import {
  useOrganizationAdminLogo,
  useSuperAdminLogo,
} from "../utils/brandingLogo";
import { getUserRole, hasModulePermission, hasRole, isAdmin, isOnboardingUser, isSuperAdmin, modulePermissionMatches } from "../utils/authorization";
import { usePermissionScope } from "../context/usePermissionScope";
import { useTenantFeatures } from "../context/TenantFeatureContext";

const SUPER_ADMIN_EXPANDABLE_MENUS = [];

const SUPER_ADMIN_STATIC_MENUS = [
  {
    to: "/super-admin/dashboard",
    icon: FaTachometerAlt,
    label: "Dashboard"
  },
  // --- old: Admin Management, replaced by Organizations ---
  // {
  //   to: "/super-admin/administration/admins",
  //   icon: FaUsers,
  //   label: "Admin Management"
  // },
  {
    to: "/super-admin/demo-requests",
    icon: FaEnvelopeOpenText,
    label: "Demo Requests"
  },
  {
    to: "/super-admin/administration/organizations",
    icon: FaBuilding,
    label: "Organizations"
  },
  {
    to: "/super-admin/administration/subscriptions",
    icon: FaCreditCard,
    label: "Subscription Management"
  },
  {
    to: "/super-admin/administration/permissions",
    icon: FaShieldAlt,
    label: "Permissions"
  },
  // {
  //   to: "/super-admin/billing",
  //   icon: FaMoneyBillWave,
  //   label: "Billing"
  // },
  {
    to: "/superadmin/settings",
    icon: FaCog,
    label: "Settings"
  }
];

const EXPANDABLE_MENUS = [
  {
    key: "employees",
    label: "Employees",
    icon: FaUsers,
    items: [
      {
        to: "/employees",
        icon: FaList,
        label: "Employee List",
        permission: "Employees"
      },
      {
        to: "/admin/onboarding",
        icon: FaUserTie,
        label: "Onboarding List",
        permission: "Onboarding List"
      },
      {
        to: "/add-employee",
        icon: FaUsers,
        label: "Add Details",
        permission: "Add Employee"
      }]

  },
  {
    key: "company",
    label: "Company",
    icon: FaBuilding,
    items: [
      {
        to: "/company",
        icon: FaBuilding,
        label: "Company Details",
        permission: "Company Details"
      },
      {
        to: "/projects",
        icon: FaList,
        label: "Projects",
        permission: "Projects"
      },
      {
        to: "/holidays",
        icon: FaCalendarAlt,
        label: "Holidays",
        permission: "Holidays"
      }]

  },
  {
    key: "masters",
    label: "Masters",
    icon: FaShieldAlt,
    items: [
      {
        to: "/roles",
        icon: FaShieldAlt,
        label: "Roles",
        permission: "Roles"
      },
      {
        to: "/assets",
        icon: FaLaptop,
        label: "Assets",
        permission: "Assets"
      },
      {
        to: "/clients",
        icon: FaUserTie,
        label: "Clients",
        permission: "Clients"
      },
      {
        to: "/departments",
        icon: FaBuilding,
        label: "Departments",
        permission: "Departments"
      }]

  },
  {
    key: "logistics",
    label: "Logistics",
    suite: "Logistics",
    icon: FaTruck,
    items: [
      { to: "/logistics/dashboard", icon: FaTachometerAlt, label: "Logistics Dashboard", permission: "Logistics Dashboard", permissionId: 1001, suite: "Logistics" },
      { to: "/logistics/masters", icon: FaList, label: "Logistics Masters", permission: "Logistics Masters", permissionId: 1002, suite: "Logistics" },
      { to: "/logistics/fleet", icon: FaTruck, label: "Fleet Management", permission: "Fleet Management", permissionId: 1003, suite: "Logistics" },
      { to: "/logistics/drivers", icon: FaUsers, label: "Driver Management", permission: "Driver Management", permissionId: 1004, suite: "Logistics" },
      {
        to: "/logistics/bookings",
        icon: FaBoxOpen,
        label: "Booking Management",
        permission: "Booking Management",
        permissionId: 1005,
        suite: "Logistics",
        stepPaths: ["/logistics/bookings", "/logistics/consignments"],
      },
      { to: "/logistics/dispatch", icon: FaRoute, label: "Dispatch & Trips", permission: "Dispatch & Trips", permissionId: 1006, suite: "Logistics" },
      { to: "/logistics/tracking", icon: FaRoute, label: "Live Tracking", permission: "Live Tracking", permissionId: 1007, suite: "Logistics" },
      {
        to: "/logistics/driver-app",
        icon: FaLaptop,
        label: "Driver Mobile App",
        permission: "Driver Mobile App",
        permissionId: 1008,
        suite: "Logistics",
        stepPaths: ["/logistics/driver-app", "/logistics/pod-sync", "/logistics/ems-tickets"],
      },
      {
        to: "/logistics/warehouse/inbound",
        icon: FaWarehouse,
        label: "Warehouse Management",
        permission: "Warehouse Management",
        permissionId: 1009,
        suite: "Logistics",
        stepPaths: ["/logistics/warehouse", "/logistics/warehouse/inbound", "/logistics/warehouse/outbound"],
      },
      { to: "/logistics/expenses", icon: FaMoneyBillWave, label: "Expenses & Settlements", permission: "Expenses & Settlements", permissionId: 1010, suite: "Logistics" },
      { to: "/logistics/billing", icon: FaFileSignature, label: "Freight & Billing", permission: "Freight & Billing", permissionId: 1011, suite: "Logistics" },
      { to: "/logistics/compliance", icon: FaShieldAlt, label: "Compliance & Safety", permission: "Compliance & Safety", permissionId: 1012, suite: "Logistics" },
      {
        to: "/logistics/reports",
        icon: FaChartBar,
        label: "Logistics Reports",
        permission: "Logistics Reports",
        permissionId: 1013,
        suite: "Logistics",
        stepPaths: ["/logistics/reports", "/logistics/documents"],
      },
      { to: "/logistics/settings", icon: FaCog, label: "Logistics Settings", permission: "Logistics Settings", permissionId: 1014, suite: "Logistics" }
    ]
  },
  {
    key: "tickets",
    label: "Ticket Management",
    labelByRole: {
      user: "My Tickets",
      employee: "My Tickets"
    },
    icon: FaTicketAlt,
    items: [
      {
        to: "/admin/tickets",
        icon: FaList,
        label: "All Tickets",
        permission: "All Tickets"
      },
      {
        to: "/employee/my-tickets",
        icon: FaList,
        label: "My Tickets",
        permission: "My Tickets"
      }]

  },
  {
    key: "settings",
    label: "Settings",
    icon: FaCog,
    adminOnly: true,
    hidden: true,
    items: [
      { to: "/settings", icon: FaCog, label: "General Settings", adminOnly: true },
      { to: "/settings/resignation", icon: FaFileSignature, label: "Resignation", adminOnly: true },
      { to: "/settings/employee-clearance", icon: FaShieldAlt, label: "Employee Clearance", adminOnly: true },
      { to: "/settings/exit-interview", icon: FaUserTie, label: "Exit Interview", adminOnly: true },
      { to: "/settings/full-final-settlement", icon: FaMoneyBillWave, label: "Full Final Settlement", adminOnly: true },
      { to: "/settings/shift", icon: FaCalendarAlt, label: "Shift Settings", adminOnly: true },
      { to: "/settings/templates", icon: FaFileSignature, label: "Templates", adminOnly: true }]

  }];

const EXPANDABLE_MENU_PATHS = EXPANDABLE_MENUS.reduce((acc, menu) => {
  acc[menu.key] = menu.items.flatMap((item) => [item.to, ...(item.stepPaths || [])]);
  return acc;
}, SUPER_ADMIN_EXPANDABLE_MENUS.reduce((acc, menu) => {
  acc[menu.key] = menu.items.flatMap((item) => [item.to, ...(item.stepPaths || [])]);
  return acc;
}, {}));

const pathMatchesMenu = (pathname, menuKey) => {
  const menuPaths = EXPANDABLE_MENU_PATHS[menuKey] || [];

  return menuPaths.some((path) => {
    if (pathname === path) {
      return true;
    }

    return path === "/add-employee" && pathname.startsWith("/add-employee/");
  });
};

const STATIC_MENUS_BEFORE_DROPDOWNS = [
  {
    getTo: (roleName) => roleName === "admin" ? "/dashboard" : "/user-dashboard",
    icon: FaTachometerAlt,
    label: "Dashboard"
  },
  {
    to: "/user-holidays",
    icon: FaCalendarAlt,
    label: "My Holidays",
    permission: "User Holidays"
  }];

const STATIC_MENUS_AFTER_DROPDOWNS = [
  { to: "/apply-resignation", icon: FaFileSignature, label: "My Resignation", permission: "My Resignation" },
  { to: "/resignations", icon: FaFileSignature, label: "Employee Exit", permission: "EmployeeExit" },
  { to: "/clearances/pending", icon: FaShieldAlt, label: "Pending Clearances", permission: "Employee Clearance" },
  { to: "/clearances/completed", icon: FaShieldAlt, label: "Completed Clearances", permission: "Employee Clearance" },
  { to: "/exit-interviews", icon: FaFileSignature, label: "Exit Interviews", permission: "Exit Interview" },
  { to: "/settlements", icon: FaMoneyBillWave, label: "Full & Final Settlements", permission: "Full & Final Settlement" },
  {
    to: "/payroll",
    icon: FaMoneyBillWave,
    label: "Payroll",
    permission: "Payroll"
  },
  {
    to: "/user-payslip",
    icon: FaMoneyBillWave,
    label: "Payslip",
    permission: "User Payslip"
  },
  {
    to: "/reports",
    icon: FaChartBar,
    label: "Reports",
    permission: "Reports"
  },
  {
    to: "/audit-logs",
    icon: FaHistory,
    label: "Audit Logs",
    permission: "Audit Logs",
    adminOnly: true,
  },
  {
    to: "/performance",
    icon: FaChartLine,
    label: "Performance",
    permission: "Performance"
  },
  {
    to: "/offer-letters",
    icon: FaFileSignature,
    label: "Employee Letters",
    permission: "Offer Letters"
  },
  {
    to: "/attendance",
    icon: FaCalendarAlt,
    label: "Attendance",
    permission: "Attendance"
  },
  {
    to: "/user-attendance",
    icon: FaCalendarAlt,
    label: "My Attendance",
    permission: "User Attendance"
  },
  {
    to: "/teams",
    icon: FaProjectDiagram,
    label: "Teams",
    permission: "Teams"
  },
  {
    to: "/my-team",
    icon: FaProjectDiagram,
    label: "My Teams",
    permission: "My Teams",
  },
  {
    to: "/leave-management",
    icon: FaCalendarMinus,
    label: "Leave",
    permission: "Leave Management"
  },
  {
    to: "/user-leave-management",
    icon: FaCalendarMinus,
    label: "Employee Leave",
    permission: "User Leave Management"
  },
  {
    to: "/notifications",
    icon: FaBell,
    label: "Notifications",
    permission: "Notifications"
  },
  {
    to: "/user-notifications",
    icon: FaBell,
    label: "My Notifications",
    permission: "User Notifications"
  },
  {
    to: "/settings",
    icon: FaCog,
    label: "Settings",
    adminOnly: true
  },
  // {
  //   to: "/super-admin/billing",
  //   icon: FaMoneyBillWave,
  //   label: "Billing",
  //   adminOnly: true
  // }
];

const getMenuKeyFromPath = (pathname) =>
  Object.entries(EXPANDABLE_MENU_PATHS).find(([, paths]) =>
    paths.some((path) =>
      pathname === path ||
      path === "/add-employee" && pathname.startsWith("/add-employee/")
    )
  )?.[0] || null;

const getMenuLinkClassName = ({ isActive }) =>
  `menu-item ${isActive ? "active" : ""}`;

const getSubmenuLinkClassName = ({ isActive }) =>
  `submenu-item ${isActive ? "active" : ""}`;

const hasPermission = (module) => hasModulePermission(module);

const getPermissionRecordId = (permission = {}) =>
  String(
    permission.moduleId ??
    permission.ModuleId ??
    permission.permissionId ??
    permission.PermissionId ??
    permission.id ??
    permission.Id ??
    "")
    .trim();

const isSidebarPermissionVisible = (item, permissions = [], logisticsEnabled = false) => {
  if (item.suite === "Logistics") {
    if (!isSuperAdmin() && !logisticsEnabled) {
      return false;
    }

    if (isSuperAdmin()) {
      return true;
    }

    return Array.isArray(permissions)
      ? permissions.some((permission) => {
        const matchesId =
          item.permissionId !== undefined &&
          item.permissionId !== null &&
          getPermissionRecordId(permission) === String(item.permissionId);
        const matchesName =
          Boolean(item.permission) &&
          modulePermissionMatches(
            permission.moduleName ?? permission.ModuleName ?? "",
            item.permission
          );

        if (!matchesId && !matchesName) {
          return false;
        }

        const canAccess =
          permission.canAccess ??
          permission.CanAccess ??
          false;
        const canView =
          permission.canView ??
          permission.CanView ??
          false;

        return canAccess === true || canView === true;
      })
      : false;
  }

  const moduleVisible = !item.permission || hasPermission(item.permission);
  const requiredPermissionId = item.permissionId ?? null;

  if (requiredPermissionId === null || requiredPermissionId === undefined) {
    return moduleVisible;
  }

  const permissionIdVisible = Array.isArray(permissions)
    ? permissions.some((permission) => {
      if (getPermissionRecordId(permission) !== String(requiredPermissionId)) {
        return false;
      }

      const canAccess =
        permission.canAccess ??
        permission.CanAccess ??
        permission.canView ??
        permission.CanView ??
        true;

      return canAccess === true;
    })
    : false;

  return moduleVisible && permissionIdVisible;
};

function SidebarLink({ to, icon, label, compact, onClick }) {
  return (
    <NavLink
      to={to}
      className={getMenuLinkClassName}
      onClick={onClick}
      data-title={label}
      data-nav-target={to}
      title={compact ? label : undefined}>


      <span className="menu-item-icon">{React.createElement(icon)}</span>

      <span className="menu-item-label">{label}</span>

    </NavLink>);

}

function SubmenuLink({ to, icon, label, isStepActive = false, onClick }) {
  return (
    <NavLink
      to={to}
      className={({ isActive }) =>
        getSubmenuLinkClassName({ isActive: isActive || isStepActive })
      }
      onClick={onClick}
      data-title={label}
      data-nav-target={to}
      title={label}>

      <span className="submenu-item-icon">{React.createElement(icon)}</span>

      <span className="submenu-item-label">{label}</span>

    </NavLink>);

}

function Sidebar({
  collapsed,
  isMobileLayout = false,
  isMobileSidebarOpen = false,
  onNavigate
}) {
  const location = useLocation();
  const roleName = getUserRole();
  const {
    allowedModules: rawLoadedPermissions = [],
    loadingPermissions = false,
  } = usePermissionScope();
  const loadedPermissions = useMemo(
    () => (Array.isArray(rawLoadedPermissions) ? rawLoadedPermissions : []),
    [rawLoadedPermissions]
  );
  const { isLogisticsEnabled, loadingTenantFeatures = false } = useTenantFeatures();
  const superAdminUser = isSuperAdmin();
  const organizationBrandingUser =
    !superAdminUser && !isOnboardingUser();
  const { logoSrc: adminLogo, isLoading: adminLoading } =
    useOrganizationAdminLogo("sidebarLogo", organizationBrandingUser);
  const { logoSrc: superAdminLogo, isLoading: superAdminLoading } =
    useSuperAdminLogo(superAdminUser);

  const logoSrc = superAdminUser
    ? superAdminLogo || (superAdminLoading ? "" : pirnavLogo)
    : organizationBrandingUser
      ? adminLogo || (adminLoading ? "" : pirnavLogo)
      : pirnavLogo;
  const isCompact = collapsed;
  const routeMenu = isCompact ? null : getMenuKeyFromPath(location.pathname);
  const [menuState, setMenuState] = useState(() => ({
    active: routeMenu,
    interactionPath: location.pathname
  }));
  const [submenuDirections, setSubmenuDirections] = useState({});
  const menuButtonRefs = useRef({});
  const submenuRefs = useRef({});
  const activeMenu = isCompact ?
    null :
    menuState.interactionPath === location.pathname ?
      menuState.active :
      routeMenu;

  useEffect(() => {
    if (loadingPermissions || loadingTenantFeatures) {
      return;
    }

    const permissionControlledItems = [
      ...STATIC_MENUS_BEFORE_DROPDOWNS,
      ...STATIC_MENUS_AFTER_DROPDOWNS,
      ...EXPANDABLE_MENUS.flatMap((menu) => menu.items)
    ].filter((item) => item.permission || item.permissionId !== undefined);

    console.log("SIDEBAR LOGGED-IN ROLE", roleName);
    console.log("SIDEBAR LOADED PERMISSIONS", loadedPermissions);

    permissionControlledItems.forEach((item) => {
      const visible = isSidebarPermissionVisible(item, loadedPermissions, isLogisticsEnabled);

      console.log("SIDEBAR ITEM VISIBILITY", {
        label: item.label,
        permission: item.permission ?? null,
        permissionId: item.permissionId ?? null,
        visible
      });
    });
  }, [isLogisticsEnabled, loadedPermissions, loadingPermissions, loadingTenantFeatures, roleName, location.pathname]);

  const setMenuButtonRef = (menuKey) => (node) => {
    if (node) {
      menuButtonRefs.current[menuKey] = node;
      return;
    }

    delete menuButtonRefs.current[menuKey];
  };

  const setSubmenuRef = (menuKey) => (node) => {
    if (node) {
      submenuRefs.current[menuKey] = node;
      return;
    }

    delete submenuRefs.current[menuKey];
  };

  const measureSubmenuDirection = (menuKey) => {
    if (typeof window === "undefined") {
      return "down";
    }

    const button = menuButtonRefs.current[menuKey];
    const submenu = submenuRefs.current[menuKey];

    if (!button || !submenu) {
      return "down";
    }

    const rect = button.getBoundingClientRect();
    const submenuHeight =
      submenu.scrollHeight || submenu.offsetHeight || 0;
    const spaceBelow = window.innerHeight - rect.bottom;
    const spaceAbove = rect.top;
    const buffer = 16;

    if (spaceBelow >= submenuHeight + buffer) {
      return "down";
    }

    if (spaceAbove >= submenuHeight + buffer) {
      return "up";
    }

    return spaceAbove > spaceBelow ? "up" : "down";
  };

  const syncSubmenuDirection = (menuKey) => {
    const nextDirection = measureSubmenuDirection(menuKey);

    setSubmenuDirections((prev) => ({
      ...prev,
      [menuKey]: nextDirection
    }));

    return nextDirection;
  };

  useEffect(() => {
    if (isCompact || !menuState.active) {
      return undefined;
    }

    const updateDirection = () => {
      const nextDirection = measureSubmenuDirection(menuState.active);

      setSubmenuDirections((prev) => ({
        ...prev,
        [menuState.active]: nextDirection
      }));
    };

    updateDirection();
    window.addEventListener("resize", updateDirection);
    window.addEventListener("orientationchange", updateDirection);

    return () => {
      window.removeEventListener("resize", updateDirection);
      window.removeEventListener("orientationchange", updateDirection);
    };
  }, [isCompact, menuState.active]);

  const toggleMenu = (menuKey) => {
    if (isCompact) {
      return;
    }

    if (activeMenu === menuKey) {
      setMenuState({
        active: null,
        interactionPath: location.pathname
      });
      return;
    }

    syncSubmenuDirection(menuKey);

    setMenuState({
      active: menuKey,
      interactionPath: location.pathname
    });
  };

  const closeMenus = () => {
    setMenuState({
      active: null,
      interactionPath: location.pathname
    });
  };

  const handleLinkClick = () => {
    closeMenus();
    onNavigate?.();
  };

  const isMenuExpanded = (menuKey) => !isCompact && activeMenu === menuKey;
  const isMenuActive = (menuKey) =>
    pathMatchesMenu(location.pathname, menuKey) || isMenuExpanded(menuKey);

  const renderStaticMenu = (item) => {

    // Hide user menus for admin
    const adminHiddenMenus = [
      "Add Details",
      "My Holidays",
      "Employee Leave",
      "My Attendance",
      "Payslip",
      "My Notifications",
      "My Teams",
      "My Resignation"];

    if (item.hidden) {
      return null;
    }

    if (item.adminOnly && !isAdmin()) {
      return null;
    }

    if (item.userOnly && (isAdmin() || isSuperAdmin())) {
      return null;
    }

    if (isAdmin() && adminHiddenMenus.includes(item.label)) {
      return null;
    }

    if (item.permission && !(item.employeeAccessible && hasRole("employee", "user", "manager")) && !hasPermission(item.permission)) {
      return null;
    }

    const targetPath =
      typeof item.getTo === "function" ? item.getTo(roleName) : item.to;

    if (!(item.employeeAccessible && hasRole("employee", "user", "manager")) && !isSidebarPermissionVisible(item, loadedPermissions, isLogisticsEnabled)) {
      return null;
    }

    return (
      <SidebarLink
        key={item.label}
        to={targetPath}
        icon={item.icon}
        label={item.label}
        compact={isCompact}
        onClick={handleLinkClick} />);

  };

  const renderExpandableMenu = (menu) => {
    if (menu.hidden) {
      return null;
    }

    if (menu.suite === "Logistics" && !superAdminUser && !isLogisticsEnabled) {
      return null;
    }

    const visibleItems = menu.items.filter((item) => {
      if ((menu.adminOnly || item.adminOnly) && !isAdmin()) {
        return false;
      }

      // Hide Add Details for Admin
      if (isAdmin() && item.label === "Add Details") {
        return false;
      }

      // Hide My Tickets for Admin
      if (isAdmin() && item.label === "My Tickets") {
        return false;
      }

      // Hide All Tickets for non-admin users (including custom Logistics/Shared roles)
      if (!isAdmin() && item.label === "All Tickets" && !hasPermission("All Tickets")) {
        return false;
      }

      return isSidebarPermissionVisible(item, loadedPermissions, isLogisticsEnabled);
    });

    if (visibleItems.length === 0) {
      return null;
    }

    const submenuDirection = submenuDirections[menu.key] || "down";

    if (
      menu.key === "tickets" &&
      hasRole("user", "employee") &&
      visibleItems.length === 1) {
      const item = visibleItems[0];

      return (
        <SidebarLink
          key={menu.key}
          to={item.to}
          icon={menu.icon}
          label={item.label}
          compact={isCompact}
          onClick={handleLinkClick} />);

    }

    return (
      <div
        className={`menu-section ${submenuDirection === "up" ?
          "submenu-open-up" :
          "submenu-open-down"}`
        }
        key={menu.key}>


        <button
          type="button"
          className={`menu-item menu-toggle ${isMenuActive(menu.key) ? "active" : ""}`
          }
          ref={setMenuButtonRef(menu.key)}
          onClick={() => toggleMenu(menu.key)}
          data-title={menu.label}
          aria-expanded={isMenuExpanded(menu.key)}
          title={isCompact ? menu.label : undefined}>


          <span className="menu-item-icon">{React.createElement(menu.icon)}</span>



          <span className="menu-item-label">

            {menu.labelByRole?.[roleName] || menu.label}

          </span>

          <span className="menu-arrow-wrap">

            <FaChevronDown
              className={`menu-arrow ${isMenuExpanded(menu.key) ? "rotated" : ""}`
              } />


          </span>

        </button>



        {!isCompact &&
          <div
            ref={setSubmenuRef(menu.key)}
            className={`submenu-shell ${isMenuExpanded(menu.key) ? "open" : ""}`}>


            <div className="submenu">

              {visibleItems.map((item) =>
                <SubmenuLink
                  key={item.to}
                  to={item.to}
                  icon={item.icon}
                  label={item.label}
                  isStepActive={Boolean(item.stepPaths?.includes(location.pathname))}
                  onClick={handleLinkClick} />

              )}

            </div>

          </div>
        }

      </div>);

  };

  const renderSuperAdminMenu = () =>
    <>

      <SidebarLink
        to="/super-admin/dashboard"
        icon={FaTachometerAlt}
        label="Dashboard"
        compact={isCompact}
        onClick={handleLinkClick} />


      {SUPER_ADMIN_EXPANDABLE_MENUS.map(renderExpandableMenu)}

      {SUPER_ADMIN_STATIC_MENUS.filter((item) => item.label !== "Dashboard").map((item) =>
        <SidebarLink
          key={item.label}
          to={item.to}
          icon={item.icon}
          label={item.label}
          compact={isCompact}
          onClick={handleLinkClick} />

      )}

    </>;

  return (
    <>
      <aside
        className={`sidebar ${isCompact ? "collapsed" : ""} ${isMobileLayout ? "mobile-drawer" : ""} ${isMobileSidebarOpen ? "is-mobile-open" : ""}`}>

        <div className="logo">
          {logoSrc && (
            <img
              src={logoSrc}
              alt="Company logo"
              className="sidebar-logo-img"
              onError={(event) => {
                event.currentTarget.onerror = null;
                event.currentTarget.src = pirnavLogo;
              }}
            />
          )}

        </div>


        <nav className="menu">

          {isOnboardingUser() ?
            <>

              <SidebarLink
                to="/onboarding/details"
                icon={FaUsers}
                label="Add Details"
                compact={isCompact}
                onClick={handleLinkClick} />


            </> :
            superAdminUser ?
              renderSuperAdminMenu() :

              <>

                {STATIC_MENUS_BEFORE_DROPDOWNS.map(renderStaticMenu)}

                {EXPANDABLE_MENUS.map(renderExpandableMenu)}

                {STATIC_MENUS_AFTER_DROPDOWNS.map(renderStaticMenu)}

              </>
          }

        </nav>

      </aside>

    </>);

}

export default Sidebar;
