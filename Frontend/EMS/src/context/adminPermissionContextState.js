import { createContext } from "react";

// Isolated from JSX components/hooks so Vite Fast Refresh never creates a split Context identity on HMR.
export const AdminPermissionContext = createContext(null);
