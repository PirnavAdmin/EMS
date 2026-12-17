import {
  toastError,
  toastInfo,
  toastPromise,
  toastSuccess,
  toastWarning,
} from "../../../components/common/Toast/toastService";

export const logisticsToast = {
  success: toastSuccess,
  error: toastError,
  warning: toastWarning,
  info: toastInfo,
  promise: toastPromise,
};
