import React, { useEffect, useMemo, useRef, useState } from "react";
import {
  FaBars,
  FaBell,
  FaChevronDown,
  FaCloudSun,
  FaKey,
  FaMoon,
  FaSignOutAlt,
  FaSun,
  FaUser,
} from "react-icons/fa";
import { useLocation, useNavigate } from "react-router-dom";
import {
  getAuthenticatedUserSnapshot,
  getStoredAuthValue,
} from "../utils/authStorage";
import { isAdmin, isSuperAdmin } from "../utils/authorization";
import { handleAutoLogout } from "../utils/sessionManager";
import { toastError } from "../components/common/Toast/toastService";
import {
  getNotificationRoute,
  loadNotifications,
} from "../services/notificationService";
import useTheme from "../theme/useTheme";
import ChangePasswordModal from "./ChangePasswordModal";

const formatDisplayName = (value = "") =>
  String(value)
    .trim()
    .replace(/[._-]+/g, " ")
    .replace(/\s+/g, " ")
    .toLowerCase()
    .replace(/(^|\s)([a-z])/g, (match, boundary, letter) => `${boundary}${letter.toUpperCase()}`);

const getGreetingMeta = () => {
  const hour = new Date().getHours();

  if (hour < 12) {
    return {
      text: "Good Morning",
      Icon: FaSun,
    };
  }

  if (hour < 17) {
    return {
      text: "Good Afternoon",
      Icon: FaCloudSun,
    };
  }

  return {
    text: "Good Evening",
    Icon: FaMoon,
  };
};

function Header({
  collapsed = false,
  isMobileLayout = false,
  isMobileSidebarOpen = false,
  onToggle
}) {
  const navigate = useNavigate();
  const location = useLocation();
  const profileMenuRef = useRef(null);
  const {
    isDarkMode,
    isSavingTheme,
    userThemeIdentity,
    toggleUserTheme,
  } = useTheme();
  const [openProfile, setOpenProfile] = useState(false);
  const [showPasswordModal, setShowPasswordModal] = useState(false);
  const [notifications, setNotifications] = useState([]);
  const [greetingMeta, setGreetingMeta] = useState(getGreetingMeta());

  const authSnapshot = getAuthenticatedUserSnapshot();
  const role = authSnapshot.role || authSnapshot.roleName || "";
  const isAdminUser = isAdmin(role);
  const isSuperAdminUser = isSuperAdmin(role);
  const canChangeUserTheme = Boolean(userThemeIdentity);
  const email = getStoredAuthValue("email", "No Email");
  const notificationTarget = getNotificationRoute(role, authSnapshot);

  const profileLabel = useMemo(() => {
    if (isSuperAdminUser) {
      return "Super Admin";
    }

    const authUser = authSnapshot.user || {};
    const recordedName = [
      authUser.firstName ?? authUser.FirstName,
      authUser.middleName ?? authUser.MiddleName,
      authUser.lastName ?? authUser.LastName
    ].filter(Boolean).join(" ") ||
      authUser.displayName || authUser.DisplayName ||
      authUser.fullName || authUser.FullName ||
      authUser.name || authUser.Name;
    if (recordedName && !String(recordedName).includes("@")) {
      return formatDisplayName(recordedName);
    }

    const safeEmail = String(email || "").trim();
    if (!safeEmail || safeEmail === "No Email") {
      return "User";
    }

    return formatDisplayName(safeEmail.split("@")[0]);
  }, [authSnapshot.user, email, isSuperAdminUser]);
  const GreetingIcon = greetingMeta.Icon;
  const unreadCount = useMemo(
    () => notifications.filter((notification) => !notification.isRead).length,
    [notifications]
  );

  useEffect(() => {
    let isMounted = true;

    const fetchNotificationStatus = async (forceRefresh = false) => {
      const data = await loadNotifications(role, undefined, {
        forceRefresh
      });

      if (isMounted) {
        setNotifications(Array.isArray(data) ? data : []);
      }
    };

    const syncGreeting = () => {
      if (isMounted) {
        setGreetingMeta(getGreetingMeta());
      }
    };

    const handleNotificationsUpdated = (event) => {
      const nextNotifications = event?.detail?.notifications;

      if (Array.isArray(nextNotifications)) {
        if (isMounted) {
          setNotifications(nextNotifications);
        }
        return;
      }

      fetchNotificationStatus(true);
    };

    syncGreeting();
    fetchNotificationStatus();
    const interval = window.setInterval(syncGreeting, 60000);

    window.addEventListener("notificationsUpdated", handleNotificationsUpdated);

    return () => {
      isMounted = false;
      window.clearInterval(interval);
      window.removeEventListener(
        "notificationsUpdated",
        handleNotificationsUpdated
      );
    };
  }, [authSnapshot.isReady, authSnapshot.token, role]);

  useEffect(() => {
    const handleOutsideClick = (event) => {
      if (!profileMenuRef.current?.contains(event.target)) {
        setOpenProfile(false);
      }
    };

    if (openProfile) {
      window.addEventListener("pointerdown", handleOutsideClick);
    }

    return () => {
      window.removeEventListener("pointerdown", handleOutsideClick);
    };
  }, [openProfile]);

  useEffect(() => {
    const closeTimer = window.setTimeout(() => {
      setOpenProfile(false);
    }, 0);

    return () => window.clearTimeout(closeTimer);
  }, [location.pathname]);

  const headerOffset = isMobileLayout
    ? "0px"
    : collapsed
      ? "var(--layout-sidebar-collapsed-width)"
      : "var(--layout-sidebar-width)";

  const handleLogout = () => {
    handleAutoLogout({
      reason: "Header logout button clicked",
    });
  };

  const handleNotificationClick = () => {
    navigate(notificationTarget);
  };

  const handleUserThemeToggle = async () => {
    try {
      await toggleUserTheme();
    } catch (error) {
      toastError(
        error?.response?.data?.message ||
        error?.response?.data?.error ||
        "Could not save your theme. The previous theme was restored."
      );
    }
  };

  const handleProfileClick = () => {
    setOpenProfile(false);
    navigate(isSuperAdminUser ? "/super-admin/profile" : "/add-employee");
  };

  const handleChangePassword = () => {
    setOpenProfile(false);
    setShowPasswordModal(true);
  };

  return (
    <>
      <header
        className="app-header"
        style={{
          position: "fixed",
          top: 0,
          left: headerOffset,
          right: 0,
          width: `calc(100% - ${headerOffset})`,
          zIndex: isMobileLayout && isMobileSidebarOpen ? 1200 : 1000,
        }}
      >
        <div className="app-header-inner">
          <div className="app-header-left">
            <button
              type="button"
              className="sidebar-toggle"
              onClick={onToggle}
              aria-label="Toggle sidebar"
              aria-expanded={isMobileLayout ? isMobileSidebarOpen : !collapsed}
            >
              <FaBars />
            </button>

            <div className="app-header-search">
              <div
                className="app-header-search-panel"
                aria-label={greetingMeta.text}
              >
                <GreetingIcon className="app-header-greeting-icon" />
                <span className="app-header-greeting">{greetingMeta.text}</span>
              </div>
            </div>
          </div>

          <div className="app-header-right">
            {canChangeUserTheme && (
              <button
                type="button"
                className="user-theme-switch"
                role="switch"
                aria-checked={isDarkMode}
                aria-label={`Switch to ${isDarkMode ? "light" : "dark"} mode`}
                aria-busy={isSavingTheme}
                title={`Switch to ${isDarkMode ? "light" : "dark"} mode`}
                data-theme-tooltip={`Switch to ${isDarkMode ? "light" : "dark"} mode`}
                onClick={handleUserThemeToggle}
                disabled={isSavingTheme}
              >
                <span className="user-theme-track" aria-hidden="true">
                  <span className="user-theme-thumb">
                    {isDarkMode ? <FaMoon /> : <FaSun />}
                  </span>
                </span>
              </button>
            )}

            <button
              type="button"
              className="header-icon-button"
              onClick={handleNotificationClick}
              aria-label="Open notifications"
              data-nav-target={notificationTarget}
            >
              <span className="header-icon-glyph">
                <FaBell />
              </span>

              {unreadCount > 0 && (
                <span className="header-badge">
                  {unreadCount > 99 ? "99+" : unreadCount}
                </span>
              )}
            </button>

            <div className="profile-menu" ref={profileMenuRef}>
              <button
                type="button"
                className="profile-trigger"
                aria-haspopup="menu"
                aria-expanded={openProfile}
                onClick={() => setOpenProfile((prev) => !prev)}
              >
                <span className="profile-avatar">
                  {profileLabel.charAt(0).toUpperCase() || "U"}
                </span>

                <span className="profile-copy">
                  <span className="profile-name">{profileLabel}</span>
                  <span className="profile-email">{email}</span>
                </span>

                <FaChevronDown className="profile-chevron" />
              </button>

              <div className={`profile-dropdown ${openProfile ? "open" : ""}`}>
                <div className="profile-dropdown-head">
                  <strong>{profileLabel}</strong>
                  <span>{email}</span>
                </div>
                {!isAdminUser && (
                  <button
                    type="button"
                    className="profile-item"
                    onClick={handleProfileClick}
                    data-nav-target="/add-employee"
                  >
                    <span className="profile-item-icon">
                      <FaUser />
                    </span>
                    <span>My Profile</span>
                  </button>
                )}

                <button
                  type="button"
                  className="profile-item"
                  onClick={handleChangePassword}
                >
                  <span className="profile-item-icon">
                    <FaKey />
                  </span>
                  <span>Change Password</span>
                </button>

                <button
                  type="button"
                  className="profile-item danger"
                  onClick={handleLogout}
                  data-nav-target="/login"
                >
                  <span className="profile-item-icon">
                    <FaSignOutAlt />
                  </span>
                  <span>Logout</span>
                </button>
              </div>
            </div>
          </div>
        </div>
      </header>

      <ChangePasswordModal
        open={showPasswordModal}
        onClose={() => setShowPasswordModal(false)}
        role={role}
        email={email}
      />
    </>
  );
}

export default Header;
