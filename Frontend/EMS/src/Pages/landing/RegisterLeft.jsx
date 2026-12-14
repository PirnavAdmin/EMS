import React, { useMemo, useState } from "react";
import {
  FaEnvelope,
  FaEye,
  FaEyeSlash,
  FaLock,
  FaUser,
} from "react-icons/fa";
import { Link, useNavigate } from "react-router-dom";
import { toastSuccess } from "@/components/common/Toast/toastService";
import { registerUser } from "../../services/authService";
import AuthField from "./AuthField";
import {
  getPasswordRuleState,
  getPasswordStrength,
  isValidEmail,
  splitFullName,
} from "./authUtils";

const getApiBody = (response) => {
  const body = response?.data ?? response ?? {};
  return body?.data && typeof body.data === "object"
    ? { ...body, ...body.data }
    : body;
};

const getApiError = (error) => {
  const body = error?.response?.data;
  const validationMessages =
    body?.errors && typeof body.errors === "object"
      ? Object.values(body.errors).flat().filter(Boolean).join(" ")
      : "";
  const rawMessage =
    typeof body === "string"
      ? body
      : body?.message ??
        body?.Message ??
        body?.title ??
        body?.detail ??
        validationMessages;
  const message = Array.isArray(rawMessage)
    ? rawMessage.join(" ")
    : typeof rawMessage === "string"
      ? rawMessage
      : "";

  return {
    code: String(body?.code ?? body?.errorCode ?? body?.Code ?? "").toUpperCase(),
    message,
  };
};

const isAlreadyRegistered = (code, message = "") =>
  code === "ALREADY_REGISTERED" || /already registered/i.test(message);

export default function RegisterLeft() {
  const navigate = useNavigate();
  const [loading, setLoading] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [showConfirmPassword, setShowConfirmPassword] = useState(false);
  const [registrationError, setRegistrationError] = useState("");
  const [alreadyRegistered, setAlreadyRegistered] = useState(false);
  const [formData, setFormData] = useState({
    fullName: "",
    email: "",
    password: "",
    confirmPassword: "",
  });
  const [errors, setErrors] = useState({});

  const passwordStrength = useMemo(
    () => getPasswordStrength(formData.password),
    [formData.password]
  );
  const passwordRules = useMemo(
    () => getPasswordRuleState(formData.password),
    [formData.password]
  );

  const handleChange = (event) => {
    const { name, value } = event.target;
    let nextValue = value;

    if (name === "email") {
      nextValue = value.toLowerCase().replace(/\s/g, "").slice(0, 254);
      setAlreadyRegistered(false);
      setRegistrationError("");
    } else if (name === "fullName") {
      nextValue = value
        .replace(/[^A-Za-z ]/g, "")
        .replace(/\s{2,}/g, " ")
        .slice(0, 61);
      setRegistrationError("");
    } else if (name === "password" || name === "confirmPassword") {
      nextValue = value.replace(/\s/g, "").slice(0, 16);
      setRegistrationError("");
    }

    setFormData((previous) => ({ ...previous, [name]: nextValue }));
    setErrors((previous) => ({
      ...previous,
      [name]: "",
      ...(name === "password" ? { confirmPassword: "" } : {}),
    }));
  };

  const handleSubmit = async (event) => {
    event.preventDefault();
    if (loading) return;

    const fullName = formData.fullName.trim().replace(/\s+/g, " ");
    const names = splitFullName(fullName);
    const firstName = names.firstName;
    // RegisterDto requires both name fields, so single-word names populate both.
    const lastName = names.lastName || names.firstName;
    const email = formData.email.trim();
    const password = formData.password.trim();
    const confirmPassword = formData.confirmPassword.trim();
    const validationErrors = {};

    if (!fullName) {
      validationErrors.fullName = "Full Name is required.";
    } else if (firstName.length < 2 || firstName.length > 30) {
      validationErrors.fullName =
        "Full Name must have a first name of 2 to 30 characters.";
    }

    if (names.lastName && lastName.length > 30) {
      validationErrors.fullName = "Last name cannot exceed 30 characters.";
    } else if (names.lastName && lastName.length < 2) {
      validationErrors.fullName =
        "Last name must be at least 2 characters.";
    }

    if (!isValidEmail(email)) {
      validationErrors.email = "Enter a valid email address.";
    }

    if (!password) {
      validationErrors.password = "Password is required.";
    } else if (password.length < 8) {
      validationErrors.password = "Password must contain minimum 8 characters.";
    } else if (password.length > 16) {
      validationErrors.password = "Password cannot exceed 16 characters.";
    } else if (!/[A-Z]/.test(password)) {
      validationErrors.password =
        "Password must contain at least one uppercase letter.";
    } else if (!/[0-9]/.test(password)) {
      validationErrors.password = "Password must contain at least one number.";
    } else if (!/[^A-Za-z0-9]/.test(password)) {
      validationErrors.password =
        "Password must contain at least one special character.";
    }

    if (!confirmPassword) {
      validationErrors.confirmPassword = "Confirm Password is required.";
    } else if (password !== confirmPassword) {
      validationErrors.confirmPassword = "Passwords do not match.";
    }

    if (Object.keys(validationErrors).length > 0) {
      setErrors(validationErrors);
      return;
    }

    setLoading(true);
    setRegistrationError("");
    setAlreadyRegistered(false);

    try {
      const response = await registerUser(
        {
          firstName,
          lastName,
          email,
          password,
          confirmPassword,
        },
        { skipAuth: true, headers: { "Content-Type": "application/json" } }
      );
      const body = getApiBody(response);

      if (body.status === false || body.Status === false) {
        const code = String(
          body.code ?? body.errorCode ?? body.Code ?? ""
        ).toUpperCase();
        const message = body.message ?? body.Message ?? "";
        setRegistrationError(
          message || "Registration could not be completed. Please try again."
        );
        setAlreadyRegistered(isAlreadyRegistered(code, message));
        return;
      }

      toastSuccess("Registration successful. Please sign in.");
      navigate("/login");
    } catch (error) {
      const apiError = getApiError(error);
      setRegistrationError(
        apiError.message || "Registration failed. Please try again."
      );
      setAlreadyRegistered(
        isAlreadyRegistered(apiError.code, apiError.message)
      );
    } finally {
      setLoading(false);
    }
  };

  return (
    <>
      <div className="auth-card-top">
        <div className="auth-card-head">
          <p className="auth-eyebrow">Employee Registration</p>
          <h2 className="auth-card-title">
            Create Your Peoplehrsync Account
          </h2>
        </div>
      </div>

      <form className="auth-form" onSubmit={handleSubmit} noValidate>
        <AuthField
          label="Full Name"
          name="fullName"
          value={formData.fullName}
          onChange={handleChange}
          autoComplete="name"
          placeholder="Enter your full name"
          icon={FaUser}
          error={errors.fullName}
          maxLength={61}
          required
        />
        <AuthField
          label="Email Address"
          name="email"
          type="email"
          value={formData.email}
          onChange={handleChange}
          autoComplete="email"
          placeholder="Enter your email address"
          icon={FaEnvelope}
          error={errors.email}
          maxLength={254}
          required
        />
        <AuthField
          label="Password"
          name="password"
          type={showPassword ? "text" : "password"}
          value={formData.password}
          onChange={handleChange}
          autoComplete="new-password"
          placeholder="Enter password"
          icon={FaLock}
          error={errors.password}
          required
          action={{
            label: showPassword ? "Hide password" : "Show password",
            icon: showPassword ? <FaEye /> : <FaEyeSlash />,
            onClick: () => setShowPassword((previous) => !previous),
          }}
        />
        <div className="auth-strength-card">
          <div className="auth-strength-head">
            <span>Password Strength</span>
            <span className={`auth-strength-pill ${passwordStrength.tone}`}>
              {passwordStrength.label}
            </span>
          </div>
          <div className="auth-strength-bars" aria-hidden="true">
            {Array.from({ length: 4 }).map((_, index) => (
              <span
                key={index}
                className={`auth-strength-bar ${
                  index < passwordStrength.score
                    ? `auth-strength-bar-${passwordStrength.tone}`
                    : ""
                }`}
              />
            ))}
          </div>
          <div className="auth-rule-list">
            {passwordRules.map((rule) => (
              <span
                key={rule.id}
                className={`auth-rule-item ${rule.passed ? "passed" : ""}`}
              >
                {rule.label}
              </span>
            ))}
          </div>
        </div>
        <AuthField
          label="Confirm Password"
          name="confirmPassword"
          type={showConfirmPassword ? "text" : "password"}
          value={formData.confirmPassword}
          onChange={handleChange}
          autoComplete="new-password"
          placeholder="Re-enter password"
          icon={FaLock}
          error={errors.confirmPassword}
          required
          action={{
            label: showConfirmPassword
              ? "Hide confirm password"
              : "Show confirm password",
            icon: showConfirmPassword ? <FaEye /> : <FaEyeSlash />,
            onClick: () => setShowConfirmPassword((previous) => !previous),
          }}
        />
        {registrationError && (
          <p className="auth-field-error" role="alert">
            {registrationError}
          </p>
        )}
        {alreadyRegistered && (
          <p className="auth-card-subtitle">
            <Link to="/login" className="auth-link">
              Go to Login
            </Link>
          </p>
        )}
        <button
          type="submit"
          className="auth-primary-button"
          disabled={loading}
        >
          {loading ? "Creating account..." : "Create Account"}
        </button>
      </form>

      <p className="auth-footer">
        Already have an account?
        <Link to="/login" className="auth-link">
          Sign in
        </Link>
      </p>
    </>
  );
}
