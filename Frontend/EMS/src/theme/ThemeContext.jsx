import React, {
  useCallback,
  useEffect,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { useLocation } from "react-router-dom";
import api from "../api/axiosInstance";
import { getStoredToken } from "../utils/authStorage";
import {
  applyTheme,
  FALLBACK_THEME_MODE,
  getStoredThemeIdentity,
  getStoredThemeMode,
  getThemeDetails,
  getUserThemeValue,
  storeThemeMode,
  THEME_OPTIONS,
} from "./themeConfig";
import { ThemeContext } from "./themeContextState.js";

const getCurrentIdentity = () => {
  const token = getStoredToken();
  const userThemeIdentity = getStoredThemeIdentity();

  return token && userThemeIdentity
    ? { token, userThemeIdentity, key: `${userThemeIdentity}:${token}` }
    : null;
};

const normalizeApiTheme = (value) => {
  const theme = String(value ?? "").trim().toLowerCase();

  if (theme !== "light" && theme !== "dark") {
    throw new Error("The user theme response was invalid.");
  }

  return theme === "dark" ? "dark-executive" : "light";
};

export const ThemeProvider = ({ children }) => {
  const location = useLocation();
  const initialUserThemeIdentity = getStoredToken()
    ? getStoredThemeIdentity()
    : "";
  const [userThemeIdentity, setUserThemeIdentity] = useState(initialUserThemeIdentity);
  const [themeMode, setThemeModeState] = useState(() =>
    getStoredThemeMode(initialUserThemeIdentity)
  );
  const [isSavingTheme, setIsSavingTheme] = useState(false);
  const themeModeRef = useRef(themeMode);
  const activeIdentityRef = useRef("");
  const requestSequenceRef = useRef(0);
  const savingRef = useRef(false);

  useLayoutEffect(() => {
    const storedUserThemeIdentity = getStoredToken()
      ? getStoredThemeIdentity()
      : "";

    if (storedUserThemeIdentity !== userThemeIdentity) {
      const cachedTheme = getStoredThemeMode(storedUserThemeIdentity);

      setUserThemeIdentity(storedUserThemeIdentity);
      themeModeRef.current = cachedTheme;
      setThemeModeState(cachedTheme);
      applyTheme(cachedTheme, { animate: false });
    }
  }, [location.pathname, userThemeIdentity]);

  useEffect(() => {
    applyTheme(themeMode);
  }, [themeMode]);

  const synchronizeUserTheme = useCallback(async (force = false) => {
    const identity = getCurrentIdentity();

    if (!identity) {
      activeIdentityRef.current = "";
      requestSequenceRef.current += 1;
      setUserThemeIdentity("");
      themeModeRef.current = FALLBACK_THEME_MODE;
      setThemeModeState(FALLBACK_THEME_MODE);
      return;
    }

    if (savingRef.current && activeIdentityRef.current === identity.key) {
      return;
    }

    if (!force && activeIdentityRef.current === identity.key) {
      return;
    }

    activeIdentityRef.current = identity.key;
    const requestSequence = ++requestSequenceRef.current;
    const cachedTheme = getStoredThemeMode(identity.userThemeIdentity);

    setUserThemeIdentity(identity.userThemeIdentity);
    themeModeRef.current = cachedTheme;
    setThemeModeState(cachedTheme);

    try {
      const response = await api.get("/users/me/theme");
      const savedTheme = normalizeApiTheme(response?.data?.theme);

      if (
        requestSequence !== requestSequenceRef.current ||
        getCurrentIdentity()?.key !== identity.key
      ) {
        return;
      }

      storeThemeMode(identity.userThemeIdentity, savedTheme);
      themeModeRef.current = savedTheme;
      setThemeModeState(savedTheme);
    } catch (error) {
      if (
        requestSequence === requestSequenceRef.current &&
        getCurrentIdentity()?.key === identity.key
      ) {
        console.error("Could not load the user theme.", error);
      }
    }
  }, []);

  useEffect(() => {
    void synchronizeUserTheme();
  }, [location.pathname, synchronizeUserTheme]);

  useEffect(() => {
    const refreshUserTheme = () => {
      void synchronizeUserTheme(true);
    };

    const clearThemeAfterLogout = () => {
      activeIdentityRef.current = "";
      requestSequenceRef.current += 1;
      setUserThemeIdentity("");
      themeModeRef.current = FALLBACK_THEME_MODE;
      setThemeModeState(FALLBACK_THEME_MODE);
    };

    window.addEventListener("focus", refreshUserTheme);
    window.addEventListener("ems-auth-cleared", clearThemeAfterLogout);

    return () => {
      window.removeEventListener("focus", refreshUserTheme);
      window.removeEventListener("ems-auth-cleared", clearThemeAfterLogout);
    };
  }, [synchronizeUserTheme]);

  const toggleUserTheme = useCallback(async () => {
    const identity = getCurrentIdentity();

    if (!identity) {
      throw new Error("The user theme is unavailable until you sign in.");
    }

    if (savingRef.current) {
      return;
    }

    const previousTheme = themeModeRef.current;
    const nextTheme =
      getThemeDetails(previousTheme).colorScheme === "dark"
        ? "light"
        : "dark-executive";

    requestSequenceRef.current += 1;
    savingRef.current = true;
    setIsSavingTheme(true);
    themeModeRef.current = nextTheme;
    setUserThemeIdentity(identity.userThemeIdentity);
    setThemeModeState(nextTheme);
    storeThemeMode(identity.userThemeIdentity, nextTheme);

    try {
      const response = await api.put("/users/me/theme", {
        theme: getUserThemeValue(nextTheme),
      });
      const savedTheme = normalizeApiTheme(response?.data?.theme);

      storeThemeMode(identity.userThemeIdentity, savedTheme);

      if (getCurrentIdentity()?.key === identity.key) {
        activeIdentityRef.current = identity.key;
        themeModeRef.current = savedTheme;
        setThemeModeState(savedTheme);
      }
    } catch (error) {
      storeThemeMode(identity.userThemeIdentity, previousTheme);

      if (getCurrentIdentity()?.key === identity.key) {
        themeModeRef.current = previousTheme;
        setThemeModeState(previousTheme);
      }

      throw error;
    } finally {
      savingRef.current = false;
      setIsSavingTheme(false);
    }
  }, []);

  const value = useMemo(() => ({
    themeMode,
    activeTheme: getThemeDetails(themeMode),
    themeOptions: THEME_OPTIONS,
    isDarkMode: getThemeDetails(themeMode).colorScheme === "dark",
    userThemeIdentity,
    isSavingTheme,
    toggleUserTheme,
  }), [
    isSavingTheme,
    themeMode,
    toggleUserTheme,
    userThemeIdentity,
  ]);

  return (
    <ThemeContext.Provider value={value}>
      {children}
    </ThemeContext.Provider>
  );
};

export default ThemeProvider;
