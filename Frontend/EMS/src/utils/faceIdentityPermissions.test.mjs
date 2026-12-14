import assert from "node:assert/strict";
import test from "node:test";
import {
  FACE_IDENTITY_MODULE_NAMES,
  buildGroupedPermissionRows,
  getFaceIdentityGroupSummary,
  resolveFaceIdentityCapabilities,
} from "./faceIdentityPermissions.js";

test("buildGroupedPermissionRows groups the 5 Face Identity modules directly after Attendance", () => {
  const input = [
    { moduleId: 46, moduleName: "Dashboard", canView: true, canAccess: true },
    { moduleId: 50, moduleName: "Attendance", canView: true, canAccess: true },
    { moduleId: 84, moduleName: FACE_IDENTITY_MODULE_NAMES.RE_REGISTER, canView: false, canAccess: false },
    { moduleId: 81, moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_MODULE, canView: true, canAccess: true },
    { moduleId: 85, moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_HISTORY, canView: false, canAccess: false },
    { moduleId: 82, moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_FACES, canView: true, canAccess: true },
    { moduleId: 83, moduleName: FACE_IDENTITY_MODULE_NAMES.REGISTER_FACE, canView: true, canAccess: true },
    { moduleId: 55, moduleName: "Payroll", canView: true, canAccess: true },
  ];

  const grouped = buildGroupedPermissionRows(input);

  assert.equal(grouped.length, 4);
  assert.equal(grouped[0].type, "module");
  assert.equal(grouped[0].permission.moduleName, "Dashboard");
  assert.equal(grouped[1].type, "module");
  assert.equal(grouped[1].permission.moduleName, "Attendance");
  assert.equal(grouped[2].type, "face-identity-group");
  assert.equal(grouped[3].type, "module");
  assert.equal(grouped[3].permission.moduleName, "Payroll");

  const childNames = grouped[2].children.map((c) => c.meta.label);
  assert.deepEqual(childNames, [
    "View Face Identity",
    "View Registered Faces",
    "Register Face",
    "Re-register Face",
    "View Face Verification History",
  ]);
});

test("getFaceIdentityGroupSummary computes partial and full access accurately", () => {
  const input = [
    { moduleId: 81, moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_MODULE, canView: true, canAdd: true, canEdit: true, canDelete: true, canAccess: true },
    { moduleId: 82, moduleName: FACE_IDENTITY_MODULE_NAMES.VIEW_FACES, canView: true, canAdd: false, canEdit: false, canDelete: false, canAccess: true },
    { moduleId: 83, moduleName: FACE_IDENTITY_MODULE_NAMES.REGISTER_FACE, canView: false, canAdd: false, canEdit: false, canDelete: false, canAccess: false },
  ];

  const [group] = buildGroupedPermissionRows(input);
  const summary = getFaceIdentityGroupSummary(group.children);

  assert.equal(summary.enabledCount, 2);
  assert.equal(summary.anyCanAccess, true);
  assert.equal(summary.allCanAccess, false);
  assert.equal(summary.allCanView, false);
});

test("resolveFaceIdentityCapabilities maps permission checks independently", () => {
  const granted = new Set([
    FACE_IDENTITY_MODULE_NAMES.VIEW_MODULE,
    FACE_IDENTITY_MODULE_NAMES.VIEW_FACES,
    FACE_IDENTITY_MODULE_NAMES.REGISTER_FACE,
  ]);

  const capabilities = resolveFaceIdentityCapabilities((moduleName) => granted.has(moduleName));

  assert.deepEqual(capabilities, {
    canViewModule: true,
    canViewFaces: true,
    canRegisterFace: true,
    canReRegister: false,
    canViewHistory: false,
  });
});
