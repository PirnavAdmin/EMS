import test from "node:test";
import assert from "node:assert/strict";
import { getMyTeamAssignmentDisplayDays } from "./teamUtils.js";

test("My Team uses reporting and override assignments from the selected response", () => {
  assert.deepEqual(
    getMyTeamAssignmentDisplayDays(
      { customReportingDays: false, overrideWfoDays: null, overrideWfhDays: ["Fri"] },
      { reportingDays: ["Mon", "Wed"] }
    ),
    { wfoDays: ["Mon", "Wed"], wfhDays: ["Fri"] }
  );
});

test("My Team does not synthesize assignments from null selected-week values", () => {
  assert.deepEqual(
    getMyTeamAssignmentDisplayDays(
      { customReportingDays: false, overrideWfoDays: null, overrideWfhDays: null },
      { reportingDays: null }
    ),
    { wfoDays: [], wfhDays: [] }
  );
});

test("My Team uses employee overrides when custom reporting days are enabled", () => {
  assert.deepEqual(
    getMyTeamAssignmentDisplayDays(
      { customReportingDays: true, overrideWfoDays: ["Tue"], overrideWfhDays: ["Thu"] },
      { reportingDays: ["Mon", "Wed", "Fri"] }
    ),
    { wfoDays: ["Tue"], wfhDays: ["Thu"] }
  );
});
