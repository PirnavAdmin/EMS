// import React, { useState, useEffect } from "react";
// import "./LeaveManagement.css";
// import api from "../api/axiosInstance";
// import { API_ENDPOINTS, buildApiUrl } from "../api/endpoints";
// import {
//   FaUserInjured,
//   FaBookOpen,
//   FaRegCalendarAlt,
//   FaTrash,
//   FaPaperclip
// } from "react-icons/fa";
// import { toast } from "../components/common/Toast/toastService";
// import AppDatePicker from "../components/AppDatePicker";
// import { formatDate, isDateRangeValid, toIsoDateString } from "../utils/date";
// import { extractCollection, sortByRecency } from "../utils/collections";
// import {
//   CardSkeleton,
//   FormSkeleton,
//   TableSkeleton
// } from
//   "../components/Skeletons";
// import {
//   applyWfh,
//   cancelLeave,     // <-- Import cancelLeave
//   cancelWfh,
//   createLeaveRequest,
//   getLeaveRequests,
//   getMyLeaveBalance,
//   getMyWfhRequests,
// } from "../services/leaveService";

// const getLeaveRecordId = (leave) => {
//   const value =
//     leave?.id ??
//     leave?.leaveId ??
//     leave?.leave_Id ??
//     leave?.leaveID ??
//     leave?.leaveRequestId ??
//     leave?.leave_Request_Id ??
//     null;

//   if (value === null || value === undefined) {
//     return null;
//   }

//   if (
//     typeof value === "string" &&
//     !value.trim()) {
//     return null;
//   }

//   return value;
// };

// const buildLeaveIdentifierFields = (
//   value) => {
//   const resolvedLeaveId =
//     getLeaveRecordId(
//       typeof value === "object" &&
//         value !== null ?
//         value :
//         { id: value }
//     );

//   if (resolvedLeaveId === null) {
//     return {};
//   }

//   return {
//     id: resolvedLeaveId,
//     leaveId: resolvedLeaveId,
//     leave_Id: resolvedLeaveId
//   };
// };

// const firstDefined = (...values) =>
//   values.find((value) => value !== undefined && value !== null && value !== "");

// const normalizeLeaveBalanceCards = (payload) => {
//   const data = payload?.data || payload || {};
//   const types = [
//     ["Annual Leave", ["annualLeave", "AnnualLeave", "annual"]],
//     ["Casual Leave", ["casualLeave", "CasualLeave", "casual"]],
//     ["Medical Leave", ["medicalLeave", "MedicalLeave", "medical"]],
//     ["Sick Leave", ["sickLeave", "SickLeave", "sick"]],
//     ["Comp Off", ["compOff", "CompOff", "compensatoryOff"]],
//     ["LOP", ["lop", "LOP", "lossOfPay"]],
//     ["Remaining Leave", ["remainingLeave", "RemainingLeave", "remaining"]],
//     ["Total Leave", ["totalLeave", "TotalLeave", "total"]],
//     ["Consumed Leave", ["consumedLeave", "ConsumedLeave", "used"]]];

//   return types.map(([label, keys]) => {
//     const value = firstDefined(...keys.map((key) => data[key]), 0);
//     const displayValue = typeof value === "object" ?
//       firstDefined(value.remaining, value.Remaining, value.balance, value.Balance, value.total, value.Total, 0) :
//       value;

//     return { label, value: displayValue };
//   });
// };

// const truncateText = (text, maxLength = 15) => {
//   const value = String(text ?? "");

//   if (value.length <= maxLength) {
//     return value;
//   }

//   return `${value.slice(0, maxLength)}...`;
// };

// const resolveEndpoint = (endpoint, label) => {
//   const resolved = typeof endpoint === "string" ?
//     endpoint.trim() :
//     "";

//   if (!resolved) {

//     return null;
//   }

//   return resolved;
// };

// const getRequestUrl = (endpoint) => {
//   try {
//     return api.getUri({
//       url: endpoint,
//       method: "get"
//     });
//   } catch (error) {

//     return `${api.defaults.baseURL || ""}${endpoint || ""}`;
//   }
// };

// function UserLeaveManagement() {
//   const getToken = () =>
//     localStorage.getItem("token") || sessionStorage.getItem("token");

//   // ✅ use backend values here
//   const [form, setForm] = useState({
//     leaveType: "",
//     fromDate: "",
//     toDate: "",
//     reason: "",
//     attachment: null
//   });

//   const [leaveData, setLeaveData] = useState([]);
//   // const [balance, setBalance] = useState(null);
//   const [loading, setLoading] = useState(false);
//   const [initialLoading, setInitialLoading] = useState(true);
//   const [wfhData, setWfhData] = useState([]);
//   const [leaveBalance, setLeaveBalance] = useState([]);
//   const [balanceError, setBalanceError] = useState("");
//   const [textDetails, setTextDetails] = useState(null);

//   const showTextDetails = (label, value) => {
//     const text = String(value ?? "");

//     if (text.length > 15) {
//       setTextDetails({ label, text });
//     }
//   };

//   const handleChange = (e) => {
//     setForm({
//       ...form,
//       [e.target.name]: e.target.value
//     });
//   };

//   const handleAttachmentChange = (e) => {
//     const file = e.target.files?.[0] || null;

//     setForm({
//       ...form,
//       attachment: file
//     });
//   };

//   // const fetchBalance = async () => {
//   //   const token = getToken();
//   //   if (!token) {
//   //     return;
//   //   }

//   //   try {

//   //     const res = await api.get(API_ENDPOINTS.leave.balance, {
//   //       headers: {
//   //         Authorization: `Bearer ${token}`,
//   //         "Content-Type": "application/json",
//   //       }
//   //     });

//   //     const data = res.data || {};

//   //     const formattedBalance = {
//   //       sick: data?.sick ?? { used: 0, total: 0, remaining: 0 },
//   //       earned: data?.earned ?? { used: 0, total: 0, remaining: 0 },
//   //       casual: data?.casual ?? { used: 0, total: 0, remaining: 0 }
//   //     };

//   //     setBalance(formattedBalance);
//   //   } catch (error) {
//   //     toast.error("Failed to fetch balance");
//   //   }
//   // };

//   const fetchLeaves = async () => {
//     const token = getToken();
//     if (!token) return;

//     try {
//       const res = await getLeaveRequests({
//         headers: {
//           Authorization: `Bearer ${token}`
//         }
//       });

//       const data = extractCollection(res.data);

//       setLeaveData(
//         sortByRecency(data).map(
//           (leave) => ({
//             ...leave,
//             ...buildLeaveIdentifierFields(
//               leave
//             )
//           })
//         )
//       );
//     } catch (err) {

//       const message =
//         err.response?.data?.message ||
//         err.response?.data ||
//         "Error applying leave";

//       toast.error(message);
//     }
//   };

//   const fetchMyWFH = async () => {
//     const token = getToken();

//     if (!token) {

//       setWfhData([]);
//       return [];
//     }

//     const endpoint = resolveEndpoint(
//       API_ENDPOINTS.wfh?.my ?? API_ENDPOINTS.wfh?.myWfh,
//       "WFH"
//     );

//     if (!endpoint) {
//       setWfhData([]);
//       toast.error("WFH endpoint is not configured. Showing leave data only.");
//       return [];
//     }

//     const requestUrl = getRequestUrl(endpoint);

//     try {

//       const res = await getMyWfhRequests(
//         {
//           headers: {
//             Authorization: `Bearer ${token}`
//           }
//         }
//       );

//       const data = extractCollection(res.data);

//       setWfhData(sortByRecency(data));

//       return data;

//     } catch (err) {

//       setWfhData([]);

//       toast.error(
//         "Unable to load Work From Home requests. Showing leave data only."
//       );

//       return [];

//     }
//   };

//   const fetchBalance = async () => {
//     try {
//       setBalanceError("");
//       const res = await getMyLeaveBalance({
//         headers: {
//           Authorization: `Bearer ${getToken()}`
//         }
//       });
//       setLeaveBalance(normalizeLeaveBalanceCards(res.data));
//     } catch (error) {

//       setBalanceError("Unable to load leave balance.");
//       setLeaveBalance([]);
//     }
//   };

//   useEffect(() => {
//     const loadPageData = async () => {
//       setInitialLoading(true);

//       try {
//         const results = await Promise.allSettled([
//           fetchLeaves(),
//           fetchMyWFH(),
//           fetchBalance()]
//         );

//       } finally {
//         setInitialLoading(false);
//       }
//     };

//     loadPageData();
//   }, []);
//   const isWeekendOnlyRange = (fromDate, toDate) => {
//     const start = new Date(fromDate);
//     const end = new Date(toDate);

//     for (let d = new Date(start); d <= end; d.setDate(d.getDate() + 1)) {
//       const day = d.getDay();

//       // Monday to Friday exists
//       if (day !== 0 && day !== 6) {
//         return false;
//       }
//     }

//     return true;
//   };

//   const getLeaveDurationInDays = (fromDate, toDate) => {
//     const start = new Date(fromDate);
//     const end = new Date(toDate);

//     // Normalize time to avoid timezone/DST issues
//     start.setHours(0, 0, 0, 0);
//     end.setHours(0, 0, 0, 0);

//     const difference = end.getTime() - start.getTime();

//     return Math.floor(difference / (24 * 60 * 60 * 1000)) + 1;
//   };

//   const MAX_LEAVE_DAYS = 30;

//   const handleSubmit = async () => {
//     if (!form.leaveType || form.leaveType === "Select") {
//       toast.error("Please select a leave type");
//       return;
//     }

//     if (!form.fromDate || !form.toDate || !form.reason.trim()) {
//       toast.error("Please fill all fields");
//       return;
//     }

//     if (!isDateRangeValid(form.fromDate, form.toDate)) {
//       toast.error("From date cannot be after To date");
//       return;
//     }

//     const leaveDuration = getLeaveDurationInDays(
//       form.fromDate,
//       form.toDate
//     );

//     if (leaveDuration > MAX_LEAVE_DAYS) {
//       toast.error(
//         `Leave duration cannot exceed ${MAX_LEAVE_DAYS} days.`
//       );
//       return;
//     }

//     if (isWeekendOnlyRange(form.fromDate, form.toDate)) {
//       toast.error("Leave cannot be applied for weekends");
//       return;
//     }

//     const token = getToken();
//     if (!token) {
//       toast.error("User not authenticated");
//       return;
//     }

//     // ✅ safer date formatting for backend
//     const fromDate = toIsoDateString(form.fromDate);
//     const toDate = toIsoDateString(form.toDate);

//     if (!fromDate || !toDate) {
//       toast.error("Invalid date selection");
//       return;
//     }

//     const payload = new FormData();

//     payload.append("LeaveType", form.leaveType.trim());
//     payload.append("FromDate", fromDate);
//     payload.append("ToDate", toDate);
//     payload.append("Reason", form.reason.trim());

//     if (form.attachment) {
//       payload.append("Attachment", form.attachment);
//     }

//     try {
//       setLoading(true);

//       const requestConfig = {
//         headers: {
//           Authorization: `Bearer ${token}`
//         }
//       };

//       if (form.leaveType === "Work From Home") {
//         await applyWfh(payload, requestConfig);
//       } else {
//         await createLeaveRequest(payload, requestConfig);
//       }

//       toast.success("Leave applied successfully ✅");

//       await fetchLeaves();
//       await fetchMyWFH();
//       await fetchBalance();

//       setForm({
//         leaveType: "Casual",
//         fromDate: "",
//         toDate: "",
//         reason: ""
//       });
//     } catch (err) {

//       const message =
//         err.response?.data?.message ||
//         err.response?.data ||
//         "Error applying leave";

//       toast.error(message);
//     } finally {
//       setLoading(false);
//     }
//   };
//  const deleteLeave = async (leaveRecord) => {
//   const confirmCancel = window.confirm("Cancel this leave request?");
//   if (!confirmCancel) return;

//   const token = getToken();
//   if (!token) {
//     toast.error("User not authenticated");
//     return;
//   }

//   const leaveIdentifierFields = buildLeaveIdentifierFields(leaveRecord);
//   const resolvedLeaveId = leaveIdentifierFields.id;

//   if (!resolvedLeaveId) {
//     toast.error("Unable to cancel leave");
//     return;
//   }

//   try {
//     // Calls PUT /api/EmployeeLeave/cancel/{id}
//     await cancelLeave(resolvedLeaveId, {
//       headers: {
//         Authorization: `Bearer ${token}`,
//         "Content-Type": "application/json"
//       }
//     });

//     toast.success("Leave cancelled successfully");

//     await fetchLeaves();
//     await fetchBalance();
//   } catch (err) {
//     toast.error(
//       err?.response?.data?.message ||
//       err?.response?.data ||
//       "Error cancelling leave"
//     );
//   }
// };


//   const cancelWFH = async (id) => {
//     try {

//       await cancelWfh(
//         id,
//         {
//           headers: {
//             Authorization: `Bearer ${getToken()}`
//           }
//         }
//       );

//       toast.success("WFH cancelled");

//       await fetchMyWFH();

//     } catch (err) {

//       toast.error("Unable to cancel WFH");

//     }
//   };

//   // ✅ show proper label in cards/history if backend sends enum values
//   const formatLeaveType = (type) => {
//     if (type === "Sick") return "Sick Leave";
//     if (type === "Casual") return "Casual Leave";
//     if (type === "Earned") return "Earned Leave";
//     return type;
//   };

//   const combinedHistory = [

//     ...(leaveData || []).map((item) => ({
//       ...item,
//       requestType: "Leave"
//     })),

//     ...(wfhData || []).map((item) => ({
//       ...item,
//       requestType: "WFH"
//     }))];

//   // const leaveCards = balance ? [
//   //   {
//   //     title: "Sick Leave",
//   //     used: balance.sick.used,
//   //     total: balance.sick.total,
//   //     remaining: balance.sick.remaining,
//   //     icon: <FaUserInjured />,
//   //     className: "sick"
//   //   },
//   //   {
//   //     title: "Earned Leave",
//   //     used: balance.earned.used,
//   //     total: balance.earned.total,
//   //     remaining: balance.earned.remaining,
//   //     icon: <FaBookOpen />,
//   //     className: "earned"
//   //   },
//   //   {
//   //     title: "Casual Leave",
//   //     used: balance.casual.used,
//   //     total: balance.casual.total,
//   //     remaining: balance.casual.remaining,
//   //     icon: <FaRegCalendarAlt />,
//   //     className: "casual"
//   //   }
//   // ] : [];

//   const openAttachment = (leave) => {
//     if (!leave?.attachmentPath) {
//       toast.error("Attachment not available");
//       return;
//     }

//     const url = leave.attachmentPath.startsWith("http")
//       ? leave.attachmentPath
//       : `${buildApiUrl(leave.attachmentPath).replace("/api", "")}`;

//     window.open(url, "_blank", "noopener,noreferrer");
//   };

//   return (
//     initialLoading ?
//       <div
//         className="leave-page"
//         style={{
//           paddingTop: "0px",
//           marginTop: "-20px"
//         }}>

//         <h2
//           className="leave-main-title"
//           style={{
//             marginTop: "8px",
//             marginBottom: "18px"
//           }}>


//           Leave Management

//         </h2>



//         <CardSkeleton count={3} />



//         <div className="apply-card" style={{ marginTop: "18px" }}>

//           <FormSkeleton fields={5} columns={2} />

//         </div>



//         <div className="leave-history" style={{ marginTop: "18px" }}>

//           <TableSkeleton
//             rows={6}
//             columns={[
//               { width: "90px", headerWidth: "60%" },
//               { width: "150px", headerWidth: "58%" },
//               { width: "110px", headerWidth: "58%" },
//               { width: "110px", headerWidth: "58%" },
//               { width: "minmax(220px, 1fr)", headerWidth: "62%" },
//               { width: "140px", type: "status", headerWidth: "54%" },
//               { width: "90px", type: "actions", headerWidth: "54%" }]
//             } />


//         </div>

//       </div> :

//       <div
//         className="leave-page"
//         style={{
//           paddingTop: "0px",
//           marginTop: "-20px"
//         }}>

//         <h2
//           className="leave-main-title"
//           style={{
//             marginTop: "8px",
//             marginBottom: "18px"
//           }}>
//           Leave Management
//         </h2>



//         {/* <div className="leave-top-cards">

//          {!balance ? (

//            <p>Loading leave balance...</p>

//          ) : (

//            leaveCards.map((card, index) => {

//              const progress =

//                card.total > 0

//                  ? Math.min(

//                    (card.used / card.total) * 100,

//                    100

//                  )

//                  : 0;

//              return (

//                <div

//                  className="leave-summary-card"

//                  key={index}

//                >

//                  <div className="leave-card-header">

//                    <div

//                      className={`leave-icon-box ${card.className}`}

//                    >

//                      {card.icon}

//                    </div>

//                    <h4>{card.title}</h4>

//                  </div>

//                  <div className="leave-card-info">

//                    <span>

//                      Used {card.used} / {card.total}

//                    </span>

//                    <span>

//                      {card.remaining} left

//                    </span>

//                  </div>

//                  <div className="leave-progress">

//                    <div

//                      className={`leave-progress-fill ${card.className}`}

//                      style={{

//                        width: progress > 0 ? `${progress}%` : "8px"

//                      }}

//                    ></div>

//                  </div>

//                </div>

//              );

//            })

//          )}

//         </div> */}

//         <div className="apply-card">
//           <h2>Apply Leave</h2>
//           <label>Leave Type</label>
//           <select
//             name="leaveType"
//             value={form.leaveType}
//             onChange={handleChange}>
//             {/* ✅ backend values */}
//             <option value="Select">Select Leave</option>
//             <option value="Casual">Casual Leave</option>
//             <option value="Sick">Sick Leave</option>
//             <option value="Earned">Earned Leave</option>
//             <option value="Work From Home">Work From Home</option>
//           </select>

//           <div
//             className="date-row"
//             style={{
//               overflow: "visible",
//               position: "relative",
//               zIndex: 1
//             }}>

//             <div
//               style={{
//                 overflow: "visible",
//                 position: "relative"
//               }}>

//               <label>From</label>
//               <AppDatePicker
//                 name="fromDate"
//                 value={form.fromDate}
//                 onChange={handleChange} />
//             </div>

//             <div
//               style={{
//                 overflow: "visible",
//                 position: "relative"
//               }}>

//               <label>To</label>
//               <AppDatePicker
//                 name="toDate"
//                 value={form.toDate}
//                 onChange={handleChange} />
//             </div>
//           </div>

//           <label>Reason</label>

//           <textarea
//             name="reason"
//             value={form.reason}
//             onChange={handleChange}
//             placeholder="Enter reason for leave..." />

//           <div className="leave-attachment-field">
//             <label>Attachment</label>

//             <input
//               type="file"
//               name="attachment"
//               onChange={handleAttachmentChange}
//               accept="image/*,.pdf,.doc,.docx"
//             />

//             {form.attachment && (
//               <span className="attachment-file-name">
//                 {form.attachment.name}
//               </span>
//             )}
//           </div>

//           <button
//             className="submit-btn"
//             onClick={handleSubmit}
//             disabled={loading}>
//             {loading ? "Submitting..." : "Submit Application"}
//           </button>
//         </div>

//         <div className="leave-history leave-history--my-requests">
//           <h3>My Leave Requests</h3>

//           <div className="leave-history-table-scroll">

//             <table className="my-leave-requests-table">
//               <colgroup>
//                 <col style={{ width: "8%" }} />
//                 <col style={{ width: "14%" }} />
//                 <col style={{ width: "10%" }} />
//                 <col style={{ width: "10%" }} />
//                 <col style={{ width: "15%" }} />
//                 <col style={{ width: "9%" }} />
//                 <col style={{ width: "14%" }} />
//                 <col style={{ width: "15%" }} />
//                 <col style={{ width: "5%" }} />
//               </colgroup>

//               <thead>
//                 <tr>
//                   <th>Type</th>
//                   <th>Leave Type</th>
//                   <th>From</th>
//                   <th>To</th>
//                   <th>Reason</th>
//                   <th>Attachment</th>
//                   <th>Status</th>
//                   <th>Rejection Reason</th>
//                   <th>Action</th>
//                 </tr>
//               </thead>

//               <tbody>

//                 {combinedHistory.length === 0 ?
//                   <tr>
//                     <td colSpan="9" style={{ textAlign: "center" }}>
//                       No Leave Requests
//                     </td>
//                   </tr> :

//                   combinedHistory.map((leave) =>
//                     <tr key={`${leave.requestType}-${leave.id}`}>

//                       <td
//                         onClick={() => showTextDetails("Type", leave.requestType)}>
//                         {truncateText(leave.requestType)}
//                       </td>
//                       {(() => {
//                         const leaveType = formatLeaveType(leave.leaveType);

//                         return (
//                           <td
//                             onClick={() => showTextDetails("Leave Type", leaveType)}>
//                             {truncateText(leaveType)}
//                           </td>
//                         );
//                       })()}
//                       <td>{formatDate(leave.fromDate)}</td>

//                       <td>{formatDate(leave.toDate)}</td>

//                       <td
//                         className="leave-reason-cell"
//                         onClick={() => showTextDetails("Reason", leave.reason)}>


//                         {leave.reason ? truncateText(leave.reason) : "-"}
//                       </td>

//                       <td className="leave-attachment-cell">
//                         {leave.attachmentPath ? (
//                           <button
//                             type="button"
//                             className="leave-attachment-btn"
//                             onClick={() => openAttachment(leave)}
//                             title={leave.attachmentFileName || "Open attachment"}
//                           >
//                             <FaPaperclip />
//                           </button>
//                         ) : (
//                           "-"
//                         )}
//                       </td>

//                       <td>
//                         {(() => {
//                           const statusText =
//                             String(leave.status ?? "").trim() || "Pending";

//                           const normalizedStatus = statusText
//                             .toLowerCase()
//                             .replace(/[\s_-]+/g, "");

//                           const statusClass = normalizedStatus.includes("reject")
//                             ? "rejected"
//                             : normalizedStatus.includes("approve")
//                               ? "approved"
//                               : normalizedStatus.includes("cancel")
//                                 ? "cancelled"
//                                 : "pending";

//                           return (
//                             <span
//                               className={`status ${statusClass} leave-status-badge`}
//                               onClick={() => showTextDetails("Status", statusText)}
//                               title={statusText}
//                             >
//                               {truncateText(statusText, 20)}
//                             </span>
//                           );
//                         })()}
//                       </td>

//                       <td
//                         className="leave-rejection-reason-cell"
//                         onClick={() =>
//                           showTextDetails(
//                             "Rejection Reason",
//                             leave.approvalRemarks
//                           )
//                         }
//                         title={leave.approvalRemarks || "No rejection reason"}
//                       >
//                         {leave.status?.toLowerCase().includes("rejected") &&
//                           (leave.approvalRemarks)
//                           ? truncateText(
//                             leave.approvalRemarks,
//                             20
//                           )
//                           : "-"}
//                       </td>

//                       <td>
//                         {leave.status === "Pending" &&
//                           <button
//                             className="icon-delete-btn leave-action-btn"
//                             onClick={() =>
//                               leave.requestType === "WFH" ?
//                                 cancelWFH(leave.id) :
//                                 deleteLeave(leave)
//                             }>


//                             <FaTrash />

//                           </button>
//                         }

//                       </td>

//                     </tr>
//                   )
//                 }

//               </tbody>

//             </table>

//           </div>

//         </div>

//         {textDetails &&
//           <div
//             className="leave-text-details-overlay"
//             role="presentation"
//             onClick={() => setTextDetails(null)}>
//             <div
//               className="leave-text-details-modal"
//               role="dialog"
//               aria-modal="true"
//               aria-labelledby="leave-text-details-title"
//               onClick={(event) => event.stopPropagation()}>
//               <h3 id="leave-text-details-title">{textDetails.label}</h3>
//               <p>{textDetails.text}</p>
//               <button
//                 type="button"
//                 className="leave-text-details-close"
//                 onClick={() => setTextDetails(null)}>
//                 Close
//               </button>
//             </div>
//           </div>}

//       </div>);

// }

// export default UserLeaveManagement;














import React, { useState, useEffect } from "react";
import "./LeaveManagement.css";
import api from "../api/axiosInstance";
import { API_ENDPOINTS, buildApiUrl } from "../api/endpoints";
import {
  FaUserInjured,
  FaBookOpen,
  FaRegCalendarAlt,
  FaTrash,
  FaPaperclip
} from "react-icons/fa";
import { toast } from "../components/common/Toast/toastService";
import AppDatePicker from "../components/AppDatePicker";
import { formatDate, isDateRangeValid, toIsoDateString } from "../utils/date";
import { extractCollection, sortByRecency } from "../utils/collections";
import {
  CardSkeleton,
  FormSkeleton,
  TableSkeleton
} from
  "../components/Skeletons";
import {
  applyWfh,
  cancelLeave,     // <-- Import cancelLeave
  cancelWfh,
  createLeaveRequest,
  getLeaveRequests,
  getMyLeaveBalance,
  getMyLeaveTransactions,
  getMyWfhRequests,
} from "../services/leaveService";
import {
  formatLeaveTransactionRow,
  normalizePooledLeaveBalance,
} from "../Attendance/attendanceStatusUtils";

const getLeaveRecordId = (leave) => {
  const value =
    leave?.id ??
    leave?.leaveId ??
    leave?.leave_Id ??
    leave?.leaveID ??
    leave?.leaveRequestId ??
    leave?.leave_Request_Id ??
    null;

  if (value === null || value === undefined) {
    return null;
  }

  if (
    typeof value === "string" &&
    !value.trim()) {
    return null;
  }

  return value;
};

const buildLeaveIdentifierFields = (
  value) => {
  const resolvedLeaveId =
    getLeaveRecordId(
      typeof value === "object" &&
        value !== null ?
        value :
        { id: value }
    );

  if (resolvedLeaveId === null) {
    return {};
  }

  return {
    id: resolvedLeaveId,
    leaveId: resolvedLeaveId,
    leave_Id: resolvedLeaveId
  };
};

const truncateText = (text, maxLength = 15) => {
  const value = String(text ?? "");

  if (value.length <= maxLength) {
    return value;
  }

  return `${value.slice(0, maxLength)}...`;
};

const resolveEndpoint = (endpoint, label) => {
  const resolved = typeof endpoint === "string" ?
    endpoint.trim() :
    "";

  if (!resolved) {

    return null;
  }

  return resolved;
};

const getRequestUrl = (endpoint) => {
  try {
    return api.getUri({
      url: endpoint,
      method: "get"
    });
  } catch (error) {

    return `${api.defaults.baseURL || ""}${endpoint || ""}`;
  }
};

function UserLeaveManagement() {
  const getToken = () =>
    localStorage.getItem("token") || sessionStorage.getItem("token");

  // ✅ use backend values here
  const [form, setForm] = useState({
    leaveType: "",
    fromDate: "",
    toDate: "",
    reason: "",
    attachment: null
  });

  const [leaveData, setLeaveData] = useState([]);
  // const [balance, setBalance] = useState(null);
  const [loading, setLoading] = useState(false);
  const [initialLoading, setInitialLoading] = useState(true);
  const [wfhData, setWfhData] = useState([]);
  const [leaveBalance, setLeaveBalance] = useState(null);
  const [balanceError, setBalanceError] = useState("");
  const [leaveTransactions, setLeaveTransactions] = useState([]);
  const [transactionsError, setTransactionsError] = useState("");
  const [textDetails, setTextDetails] = useState(null);

  const showTextDetails = (label, value) => {
    const text = String(value ?? "");

    if (text.length > 15) {
      setTextDetails({ label, text });
    }
  };

  const handleChange = (e) => {
    setForm({
      ...form,
      [e.target.name]: e.target.value
    });
  };

  const handleAttachmentChange = (e) => {
    const file = e.target.files?.[0] || null;

    setForm({
      ...form,
      attachment: file
    });
  };

  // const fetchBalance = async () => {
  //   const token = getToken();
  //   if (!token) {
  //     return;
  //   }

  //   try {

  //     const res = await api.get(API_ENDPOINTS.leave.balance, {
  //       headers: {
  //         Authorization: `Bearer ${token}`,
  //         "Content-Type": "application/json",
  //       }
  //     });

  //     const data = res.data || {};

  //     const formattedBalance = {
  //       sick: data?.sick ?? { used: 0, total: 0, remaining: 0 },
  //       earned: data?.earned ?? { used: 0, total: 0, remaining: 0 },
  //       casual: data?.casual ?? { used: 0, total: 0, remaining: 0 }
  //     };

  //     setBalance(formattedBalance);
  //   } catch (error) {
  //     toast.error("Failed to fetch balance");
  //   }
  // };

  const fetchLeaves = async () => {
    const token = getToken();
    if (!token) return;

    try {
      const res = await getLeaveRequests({
        headers: {
          Authorization: `Bearer ${token}`
        }
      });

      const data = extractCollection(res.data);

      setLeaveData(
        sortByRecency(data).map(
          (leave) => ({
            ...leave,
            ...buildLeaveIdentifierFields(
              leave
            )
          })
        )
      );
    } catch (err) {

      const message =
        err.response?.data?.message ||
        err.response?.data ||
        "Error applying leave";

      toast.error(message);
    }
  };

  const fetchMyWFH = async () => {
    const token = getToken();

    if (!token) {

      setWfhData([]);
      return [];
    }

    const endpoint = resolveEndpoint(
      API_ENDPOINTS.wfh?.my ?? API_ENDPOINTS.wfh?.myWfh,
      "WFH"
    );

    if (!endpoint) {
      setWfhData([]);
      toast.error("WFH endpoint is not configured. Showing leave data only.");
      return [];
    }

    const requestUrl = getRequestUrl(endpoint);

    try {

      const res = await getMyWfhRequests(
        {
          headers: {
            Authorization: `Bearer ${token}`
          }
        }
      );

      const data = extractCollection(res.data);

      setWfhData(sortByRecency(data));

      return data;

    } catch (err) {

      setWfhData([]);

      toast.error(
        "Unable to load Work From Home requests. Showing leave data only."
      );

      return [];

    }
  };

  const fetchBalance = async () => {
    try {
      setBalanceError("");
      const res = await getMyLeaveBalance({
        headers: {
          Authorization: `Bearer ${getToken()}`
        },
        dedupe: false,
        cacheTTL: 0
      });
      setLeaveBalance(normalizePooledLeaveBalance(res.data));
    } catch {
      setBalanceError("Unable to load leave balance.");
      setLeaveBalance(null);
    }
  };

  const fetchLeaveTransactions = async () => {
    try {
      setTransactionsError("");
      const res = await getMyLeaveTransactions({
        headers: {
          Authorization: `Bearer ${getToken()}`
        },
        dedupe: false,
        cacheTTL: 0
      });
      const rows = extractCollection(res.data);
      setLeaveTransactions(rows.map(formatLeaveTransactionRow));
    } catch {
      setTransactionsError("Unable to load automatic attendance deduction history.");
      setLeaveTransactions([]);
    }
  };

  useEffect(() => {
    const loadPageData = async () => {
      setInitialLoading(true);

      try {
        await Promise.allSettled([
          fetchLeaves(),
          fetchMyWFH(),
          fetchBalance(),
          fetchLeaveTransactions()
        ]);
      } finally {
        setInitialLoading(false);
      }
    };

    loadPageData();
  }, []);
  const isWeekendOnlyRange = (fromDate, toDate) => {
    const start = new Date(fromDate);
    const end = new Date(toDate);

    for (let d = new Date(start); d <= end; d.setDate(d.getDate() + 1)) {
      const day = d.getDay();

      // Monday to Friday exists
      if (day !== 0 && day !== 6) {
        return false;
      }
    }

    return true;
  };

  const getLeaveDurationInDays = (fromDate, toDate) => {
    const start = new Date(fromDate);
    const end = new Date(toDate);

    // Normalize time to avoid timezone/DST issues
    start.setHours(0, 0, 0, 0);
    end.setHours(0, 0, 0, 0);

    const difference = end.getTime() - start.getTime();

    return Math.floor(difference / (24 * 60 * 60 * 1000)) + 1;
  };

  const MAX_LEAVE_DAYS = 30;

  const handleSubmit = async () => {
    if (!form.leaveType || form.leaveType === "Select") {
      toast.error("Please select a leave type");
      return;
    }

    if (!form.fromDate || !form.toDate || !form.reason.trim()) {
      toast.error("Please fill all fields");
      return;
    }

    if (!isDateRangeValid(form.fromDate, form.toDate)) {
      toast.error("From date cannot be after To date");
      return;
    }

    const leaveDuration = getLeaveDurationInDays(
      form.fromDate,
      form.toDate
    );

    if (leaveDuration > MAX_LEAVE_DAYS) {
      toast.error(
        `Leave duration cannot exceed ${MAX_LEAVE_DAYS} days.`
      );
      return;
    }

    if (isWeekendOnlyRange(form.fromDate, form.toDate)) {
      toast.error("Leave cannot be applied for weekends");
      return;
    }

    const token = getToken();
    if (!token) {
      toast.error("User not authenticated");
      return;
    }

    // ✅ safer date formatting for backend
    const fromDate = toIsoDateString(form.fromDate);
    const toDate = toIsoDateString(form.toDate);

    if (!fromDate || !toDate) {
      toast.error("Invalid date selection");
      return;
    }

    const payload = new FormData();

    payload.append("LeaveType", form.leaveType.trim());
    payload.append("FromDate", fromDate);
    payload.append("ToDate", toDate);
    payload.append("Reason", form.reason.trim());

    if (form.attachment) {
      payload.append("Attachment", form.attachment);
    }

    try {
      setLoading(true);

      const requestConfig = {
        headers: {
          Authorization: `Bearer ${token}`
        }
      };

      // if (form.leaveType === "Work From Home") {
      //   await applyWfh(payload, requestConfig);
      // } else {
      //   await createLeaveRequest(payload, requestConfig);
      // }

      // toast.success("Leave applied successfully ✅");
       
            let response;
      if (form.leaveType === "Work From Home") {
        response = await applyWfh(payload, requestConfig);
      } else {
        response = await createLeaveRequest(payload, requestConfig);
      }
 
      const successMessage =
        response?.data?.message ||
        (form.leaveType === "Work From Home"
          ? "Work From Home applied successfully ✅"
          : "Leave applied successfully ✅");
 
      toast.success(successMessage);
 

      await fetchLeaves();
      await fetchMyWFH();
      await fetchBalance();

      setForm({
        leaveType: "Casual",
        fromDate: "",
        toDate: "",
        reason: ""
      });
    } catch (err) {

      const message =
        err.response?.data?.message ||
        err.response?.data ||
        "Error applying leave";

      toast.error(message);
    } finally {
      setLoading(false);
    }
  };
 const deleteLeave = async (leaveRecord) => {
  const confirmCancel = window.confirm("Cancel this leave request?");
  if (!confirmCancel) return;

  const token = getToken();
  if (!token) {
    toast.error("User not authenticated");
    return;
  }

  const leaveIdentifierFields = buildLeaveIdentifierFields(leaveRecord);
  const resolvedLeaveId = leaveIdentifierFields.id;

  if (!resolvedLeaveId) {
    toast.error("Unable to cancel leave");
    return;
  }

  try {
    // Calls PUT /api/EmployeeLeave/cancel/{id}
    await cancelLeave(resolvedLeaveId, {
      headers: {
        Authorization: `Bearer ${token}`,
        "Content-Type": "application/json"
      }
    });

    toast.success("Leave cancelled successfully");

    await fetchLeaves();
    await fetchBalance();
  } catch (err) {
    toast.error(
      err?.response?.data?.message ||
      err?.response?.data ||
      "Error cancelling leave"
    );
  }
};


  const cancelWFH = async (id) => {
    try {

      await cancelWfh(
        id,
        {
          headers: {
            Authorization: `Bearer ${getToken()}`
          }
        }
      );

      toast.success("WFH cancelled");

      await fetchMyWFH();

    } catch (err) {

      toast.error("Unable to cancel WFH");

    }
  };

  // ✅ show proper label in cards/history if backend sends enum values
  const formatLeaveType = (type) => {
    if (type === "Sick") return "Sick Leave";
    if (type === "Casual") return "Casual Leave";
    if (type === "Earned") return "Earned Leave";
    return type;
  };

  const formatStatusLabel = (status) => {
    const rawValue = String(status ?? "").trim();
    if (!rawValue) return "Pending";

    const normalized = rawValue.toLowerCase().replace(/[\s_-]+/g, "");
    const approverMatch = rawValue.match(/(?:\bby\s+|by)(.+)$/i);
    let approver = approverMatch?.[1]?.trim();

    if (approver && approver.toLowerCase() === "ems") {
      approver = "Admin";
    }

    const isApproved = normalized.startsWith("approved") || normalized.startsWith("approveas");
    const isRejected = normalized.startsWith("rejected") || normalized.startsWith("reject");
    const isCancelled = normalized.startsWith("cancel");
    const isWfh = normalized.includes("wfh") || /\bwfh\b/i.test(rawValue);

    if (isApproved) {
      if (approver) {
        return isWfh ? `Approved As WFH by ${approver}` : `Approved by ${approver}`;
      }
      return isWfh ? "Approved As WFH" : "Approved";
    }

    if (isRejected) {
      if (approver) {
        return `Rejected by ${approver}`;
      }
      return "Rejected";
    }

    if (isCancelled) return "Cancelled";
    if (normalized === "pending") return "Pending";

    return rawValue;
  };

  const combinedHistory = [

    ...(leaveData || []).map((item) => ({
      ...item,
      requestType: "Leave"
    })),

    ...(wfhData || []).map((item) => ({
      ...item,
      requestType: "WFH"
    }))];

  // const leaveCards = balance ? [
  //   {
  //     title: "Sick Leave",
  //     used: balance.sick.used,
  //     total: balance.sick.total,
  //     remaining: balance.sick.remaining,
  //     icon: <FaUserInjured />,
  //     className: "sick"
  //   },
  //   {
  //     title: "Earned Leave",
  //     used: balance.earned.used,
  //     total: balance.earned.total,
  //     remaining: balance.earned.remaining,
  //     icon: <FaBookOpen />,
  //     className: "earned"
  //   },
  //   {
  //     title: "Casual Leave",
  //     used: balance.casual.used,
  //     total: balance.casual.total,
  //     remaining: balance.casual.remaining,
  //     icon: <FaRegCalendarAlt />,
  //     className: "casual"
  //   }
  // ] : [];

  const openAttachment = (leave) => {
    if (!leave?.attachmentPath) {
      toast.error("Attachment not available");
      return;
    }

    const url = leave.attachmentPath.startsWith("http")
      ? leave.attachmentPath
      : `${buildApiUrl(leave.attachmentPath).replace("/api", "")}`;

    window.open(url, "_blank", "noopener,noreferrer");
  };

  return (
    initialLoading ?
      <div
        className="leave-page"
        style={{
          paddingTop: "0px",
          marginTop: "-20px"
        }}>

        <h2
          className="leave-main-title"
          style={{
            marginTop: "8px",
            marginBottom: "18px"
          }}>


          Leave Management

        </h2>



        <CardSkeleton count={3} />



        <div className="apply-card" style={{ marginTop: "18px" }}>

          <FormSkeleton fields={5} columns={2} />

        </div>



        <div className="leave-history" style={{ marginTop: "18px" }}>

          <TableSkeleton
            rows={6}
            columns={[
              { width: "90px", headerWidth: "60%" },
              { width: "150px", headerWidth: "58%" },
              { width: "110px", headerWidth: "58%" },
              { width: "110px", headerWidth: "58%" },
              { width: "minmax(220px, 1fr)", headerWidth: "62%" },
              { width: "140px", type: "status", headerWidth: "54%" },
              { width: "90px", type: "actions", headerWidth: "54%" }]
            } />


        </div>

      </div> :

      <div
        className="leave-page"
        style={{
          paddingTop: "0px",
          marginTop: "-20px"
        }}>

        <h2
          className="leave-main-title"
          style={{
            marginTop: "8px",
            marginBottom: "18px"
          }}>
          Leave Management
        </h2>

        {balanceError && (
          <div className="leave-balance-error" role="alert">
            {balanceError}
          </div>
        )}

        {leaveBalance && (
          <div className="leave-balance-section">
            <div className="leave-top-cards leave-balance-cards leave-balance-cards--auto">
              {leaveBalance.cards.map((card) => (
                <div className="leave-summary-card" key={card.key}>
                  <div className="leave-card-header">
                    <h4>{card.label}</h4>
                  </div>
                  <div className="leave-card-value">
                    <strong>{card.value}</strong>
                    <span>day(s)</span>
                  </div>
                </div>
              ))}
            </div>
            {leaveBalance.policyNote && !leaveBalance.leaveCategoryConfigured && (
              <p className="leave-policy-note" role="note">
                {leaveBalance.policyNote}
              </p>
            )}
          </div>
        )}



        {/* <div className="leave-top-cards">

         {!balance ? (

           <p>Loading leave balance...</p>

         ) : (

           leaveCards.map((card, index) => {

             const progress =

               card.total > 0

                 ? Math.min(

                   (card.used / card.total) * 100,

                   100

                 )

                 : 0;

             return (

               <div

                 className="leave-summary-card"

                 key={index}

               >

                 <div className="leave-card-header">

                   <div

                     className={`leave-icon-box ${card.className}`}

                   >

                     {card.icon}

                   </div>

                   <h4>{card.title}</h4>

                 </div>

                 <div className="leave-card-info">

                   <span>

                     Used {card.used} / {card.total}

                   </span>

                   <span>

                     {card.remaining} left

                   </span>

                 </div>

                 <div className="leave-progress">

                   <div

                     className={`leave-progress-fill ${card.className}`}

                     style={{

                       width: progress > 0 ? `${progress}%` : "8px"

                     }}

                   ></div>

                 </div>

               </div>

             );

           })

         )}

        </div> */}

        <div className="apply-card">
          <h2>Apply Leave</h2>
          <label>Leave Type</label>
          <select
            name="leaveType"
            value={form.leaveType}
            onChange={handleChange}>
            {/* ✅ backend values */}
            <option value="Select">Select Leave</option>
            <option value="Casual">Casual Leave</option>
            <option value="Sick">Sick Leave</option>
            <option value="Earned">Earned Leave</option>
            <option value="Work From Home">Work From Home</option>
          </select>

          <div
            className="date-row"
            style={{
              overflow: "visible",
              position: "relative",
              zIndex: 1
            }}>

            <div
              style={{
                overflow: "visible",
                position: "relative"
              }}>

              <label>From</label>
              <AppDatePicker
                name="fromDate"
                value={form.fromDate}
                onChange={handleChange} />
            </div>

            <div
              style={{
                overflow: "visible",
                position: "relative"
              }}>

              <label>To</label>
              <AppDatePicker
                name="toDate"
                value={form.toDate}
                onChange={handleChange} />
            </div>
          </div>

          <label>Reason</label>

          <textarea
            name="reason"
            value={form.reason}
            onChange={handleChange}
            placeholder="Enter reason for leave..." />

          <div className="leave-attachment-field">
            <label>Attachment</label>

            <input
              type="file"
              name="attachment"
              onChange={handleAttachmentChange}
              accept="image/*,.pdf,.doc,.docx"
            />

            {form.attachment && (
              <span className="attachment-file-name">
                {form.attachment.name}
              </span>
            )}
          </div>

          <button
            className="submit-btn"
            onClick={handleSubmit}
            disabled={loading}>
            {loading ? "Submitting..." : "Submit Application"}
          </button>
        </div>

        <div className="leave-history leave-history--my-requests">
          <h3>My Leave Requests</h3>

          <div className="leave-history-table-scroll">

            <table className="my-leave-requests-table">
              <colgroup>
                <col style={{ width: "8%" }} />
                <col style={{ width: "14%" }} />
                <col style={{ width: "10%" }} />
                <col style={{ width: "10%" }} />
                <col style={{ width: "15%" }} />
                <col style={{ width: "9%" }} />
                <col style={{ width: "14%" }} />
                <col style={{ width: "15%" }} />
                <col style={{ width: "5%" }} />
              </colgroup>

              <thead>
                <tr>
                  <th>Type</th>
                  <th>Leave Type</th>
                  <th>From</th>
                  <th>To</th>
                  <th>Reason</th>
                  <th>Attachment</th>
                  <th>Status</th>
                  <th>Rejection Reason</th>
                  <th>Action</th>
                </tr>
              </thead>

              <tbody>

                {combinedHistory.length === 0 ?
                  <tr>
                    <td colSpan="9" style={{ textAlign: "center" }}>
                      No Leave Requests
                    </td>
                  </tr> :

                  combinedHistory.map((leave) =>
                    <tr key={`${leave.requestType}-${leave.id}`}>

                      <td
                        onClick={() => showTextDetails("Type", leave.requestType)}>
                        {truncateText(leave.requestType)}
                      </td>
                      {(() => {
                        const leaveType = formatLeaveType(leave.leaveType);

                        return (
                          <td
                            onClick={() => showTextDetails("Leave Type", leaveType)}>
                            {truncateText(leaveType)}
                          </td>
                        );
                      })()}
                      <td>{formatDate(leave.fromDate)}</td>

                      <td>{formatDate(leave.toDate)}</td>

                      <td
                        className="leave-reason-cell"
                        onClick={() => showTextDetails("Reason", leave.reason)}>


                        {leave.reason ? truncateText(leave.reason) : "-"}
                      </td>

                      <td className="leave-attachment-cell">
                        {leave.attachmentPath ? (
                          <button
                            type="button"
                            className="leave-attachment-btn"
                            onClick={() => openAttachment(leave)}
                            title={leave.attachmentFileName || "Open attachment"}
                          >
                            <FaPaperclip />
                          </button>
                        ) : (
                          "-"
                        )}
                      </td>

                      <td>
                        {(() => {
                          const rawStatus =
                            String(leave.status ?? "").trim() || "Pending";
                          const statusText = formatStatusLabel(rawStatus);

                          const normalizedStatus = rawStatus
                            .toLowerCase()
                            .replace(/[\s_-]+/g, "");

                          const statusClass = normalizedStatus.includes("reject")
                            ? "rejected"
                            : normalizedStatus.includes("approve")
                              ? "approved"
                              : normalizedStatus.includes("cancel")
                                ? "cancelled"
                                : "pending";

                          return (
                            <span
                              className={`status ${statusClass} leave-status-badge`}
                              onClick={() => showTextDetails("Status", statusText)}
                              title={statusText}
                            >
                              {truncateText(statusText, 25)}
                            </span>
                          );
                        })()}
                      </td>

                      <td
                        className="leave-rejection-reason-cell"
                        onClick={() =>
                          showTextDetails(
                            "Rejection Reason",
                            leave.approvalRemarks
                          )
                        }
                        title={leave.approvalRemarks || "No rejection reason"}
                      >
                        {leave.status?.toLowerCase().includes("rejected") &&
                          (leave.approvalRemarks)
                          ? truncateText(
                            leave.approvalRemarks,
                            20
                          )
                          : "-"}
                      </td>

                      <td>
                        {leave.status === "Pending" &&
                          <button
                            className="icon-delete-btn leave-action-btn"
                            onClick={() =>
                              leave.requestType === "WFH" ?
                                cancelWFH(leave.id) :
                                deleteLeave(leave)
                            }>


                            <FaTrash />

                          </button>
                        }

                      </td>

                    </tr>
                  )
                }

              </tbody>

            </table>

          </div>

        </div>

        <div className="leave-history leave-history--auto-deductions">
          <h3>Automatic Attendance Leave Deductions &amp; Reversals</h3>
          {transactionsError && (
            <p className="leave-balance-error" role="alert">{transactionsError}</p>
          )}
          <div className="leave-history-table-scroll">
            <table className="my-leave-requests-table">
              <thead>
                <tr>
                  <th>Attendance Date</th>
                  <th>Source</th>
                  <th>Category</th>
                  <th>Type</th>
                  <th>Paid Days</th>
                  <th>LOP Days</th>
                  <th>Balance</th>
                  <th>Reason</th>
                </tr>
              </thead>
              <tbody>
                {leaveTransactions.length === 0 ? (
                  <tr>
                    <td colSpan="8" style={{ textAlign: "center" }}>
                      No automatic half-day deductions recorded.
                    </td>
                  </tr>
                ) : (
                  leaveTransactions.map((tx) => (
                    <tr key={`auto-tx-${tx.id}`}>
                      <td>{tx.attendanceDate ? formatDate(tx.attendanceDate) : "-"}</td>
                      <td>{tx.sourceLabel}</td>
                      <td>{tx.leaveCategory}</td>
                      <td>
                        <span className={`status ${tx.badgeClass} leave-status-badge`}>
                          {tx.typeLabel}
                        </span>
                      </td>
                      <td>{tx.paidDaysLabel}</td>
                      <td>{tx.lopDaysLabel}</td>
                      <td>{tx.balanceChangeLabel}</td>
                      <td
                        className="leave-reason-cell"
                        onClick={() => showTextDetails("Transaction Reason", tx.reason)}
                        title={tx.reason}
                      >
                        {truncateText(tx.reason, 28)}
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>

        {textDetails &&
          <div
            className="leave-text-details-overlay"
            role="presentation"
            onClick={() => setTextDetails(null)}>
            <div
              className="leave-text-details-modal"
              role="dialog"
              aria-modal="true"
              aria-labelledby="leave-text-details-title"
              onClick={(event) => event.stopPropagation()}>
              <h3 id="leave-text-details-title">{textDetails.label}</h3>
              <p>{textDetails.text}</p>
              <button
                type="button"
                className="leave-text-details-close"
                onClick={() => setTextDetails(null)}>
                Close
              </button>
            </div>
          </div>}

      </div>);

}

export default UserLeaveManagement;
