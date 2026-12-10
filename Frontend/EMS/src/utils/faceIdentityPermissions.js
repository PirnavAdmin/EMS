export const FACE_IDENTITY_MODULE_NAMES = Object.freeze({
  VIEW_MODULE: "Face Identity",
  VIEW_FACES: "Face Identity - View Registered Faces",
  REGISTER_FACE: "Face Identity - Register Face",
  RE_REGISTER: "Face Identity - Re-register Face",
  VIEW_HISTORY: "Face Identity - View Verification History",
});

export const FACE_IDENTITY_SUB_MODULES = Object.freeze([
  {
    moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_MODULE,
    label: "View Face Identity",
    order: 0,
  },
  {
    moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_FACES,
    label: "View Registered Faces",
    order: 1,
  },
  {
    moduleName: FACE_IDENTITY_MODULE_NAMES.REGISTER_FACE,
    label: "Register Face",
    order: 2,
  },
  {
    moduleName: FACE_IDENTITY_MODULE_NAMES.RE_REGISTER,
    label: "Re-register Face",
    order: 3,
  },
  {
    moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_HISTORY,
    label: "View Face Verification History",
    order: 4,
  },
]);

const SUB_MODULE_BY_KEY = new Map(
  FACE_IDENTITY_SUB_MODULES.map((entry) => [
    entry.moduleName.trim().toLowerCase(),
    entry,
  ])
);

export const normalizeFaceIdentityModuleKey = (moduleName) =>
  String(moduleName ?? "").trim().toLowerCase();

export const isFaceIdentityPermissionRow = (permission) => {
  const key = normalizeFaceIdentityModuleKey(
    permission?.moduleName ?? permission?.ModuleName ?? ""
  );
  return SUB_MODULE_BY_KEY.has(key);
};

export const getFaceIdentitySubModuleMeta = (permission) => {
  const key = normalizeFaceIdentityModuleKey(
    permission?.moduleName ?? permission?.ModuleName ?? ""
  );
  return SUB_MODULE_BY_KEY.get(key) || null;
};

/**
 * Groups the granular Face Identity permission rows under one expandable
 * top-level "Face Identity" entry for permission matrix rendering while
 * leaving the underlying flat permission list intact for save payloads.
 */
export const buildGroupedPermissionRows = (permissionRows = []) => {
  const faceIdentityChildren = [];
  const otherRows = [];

  for (const permission of permissionRows) {
    const meta = getFaceIdentitySubModuleMeta(permission);
    if (meta) {
      faceIdentityChildren.push({ permission, meta });
    } else {
      otherRows.push({ type: "module", permission });
    }
  }

  if (faceIdentityChildren.length === 0) {
    return otherRows;
  }

  faceIdentityChildren.sort((a, b) => a.meta.order - b.meta.order);

  const attendanceIndex = otherRows.findIndex((entry) => {
    const key = normalizeFaceIdentityModuleKey(entry.permission?.moduleName);
    return key === "attendance" || key === "attendance management";
  });

  const groupEntry = {
    type: "face-identity-group",
    children: faceIdentityChildren,
  };

  if (attendanceIndex >= 0) {
    otherRows.splice(attendanceIndex + 1, 0, groupEntry);
  } else {
    otherRows.push(groupEntry);
  }

  return otherRows;
};

export const getFaceIdentityGroupSummary = (children = []) => {
  if (!Array.isArray(children) || children.length === 0) {
    return {
      allCanView: false,
      allCanAdd: false,
      allCanEdit: false,
      allCanDelete: false,
      allCanAccess: false,
      anyCanAccess: false,
      enabledCount: 0,
    };
  }

  let enabledCount = 0;
  let allCanView = true;
  let allCanAdd = true;
  let allCanEdit = true;
  let allCanDelete = true;
  let allCanAccess = true;

  for (const { permission } of children) {
    const canView = Boolean(permission?.canView);
    const canAdd = Boolean(permission?.canAdd);
    const canEdit = Boolean(permission?.canEdit);
    const canDelete = Boolean(permission?.canDelete);
    const canAccess = Boolean(permission?.canAccess);

    if (canView || canAdd || canEdit || canDelete || canAccess) {
      enabledCount += 1;
    }

    if (!canView) allCanView = false;
    if (!canAdd) allCanAdd = false;
    if (!canEdit) allCanEdit = false;
    if (!canDelete) allCanDelete = false;
    if (!canAccess) allCanAccess = false;
  }

  return {
    allCanView,
    allCanAdd,
    allCanEdit,
    allCanDelete,
    allCanAccess,
    anyCanAccess: enabledCount > 0,
    enabledCount,
  };
};

export const resolveFaceIdentityCapabilities = (hasPermissionFn) => {
  if (typeof hasPermissionFn !== "function") {
    return {
      canViewModule: false,
      canViewFaces: false,
      canRegisterFace: false,
      canReRegister: false,
      canViewHistory: false,
    };
  }

  return {
    canViewModule: hasPermissionFn(FACE_IDENTITY_MODULE_NAMES.VIEW_MODULE),
    canViewFaces: hasPermissionFn(FACE_IDENTITY_MODULE_NAMES.VIEW_FACES),
    canRegisterFace: hasPermissionFn(FACE_IDENTITY_MODULE_NAMES.REGISTER_FACE),
    canReRegister: hasPermissionFn(FACE_IDENTITY_MODULE_NAMES.RE_REGISTER),
    canViewHistory: hasPermissionFn(FACE_IDENTITY_MODULE_NAMES.VIEW_HISTORY),
  };
};
