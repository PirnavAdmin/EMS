import React, { useEffect } from "react";
import { Link } from "react-router-dom";
import LandingNavbar from "./LandingNavbar";
import "./PrivacyPolicy.css";

const TermsOfService = () => {
  useEffect(() => {
    window.scrollTo({ top: 0, behavior: "auto" });
  }, []);

  return (
    <div className="privacy-policy-page privacy-policy-doc-page">
      {/* ================= MAIN NAVIGATION BAR ================= */}
      <LandingNavbar fixed />

      {/* ================= DOCUMENT CONTAINER ================= */}
      <main className="privacy-policy-doc-main">
        <article
          className="privacy-policy-doc-container"
          aria-labelledby="terms-of-service-title"
        >
          {/* COMPACT DOCUMENT HEADER */}
          <header className="privacy-policy-doc-header">
            <h1 id="terms-of-service-title" className="privacy-policy-doc-title">
              TERMS AND CONDITIONS
            </h1>
          </header>

          {/* DOCUMENT BODY */}
          <div className="privacy-policy-doc-body">
            {/* INTRODUCTORY DETAILS & PREAMBLE */}
            <section className="privacy-policy-doc-section">
              <p>
                <strong>Operated by Pirnav Software Solutions Pvt. Ltd.</strong>{" "}
                | Hyderabad, Telangana, India
              </p>

              {/* <p>
                <strong>Effective Date:</strong> [Insert Date] &nbsp;|&nbsp;{" "}
                <strong>Last Updated:</strong> [Insert Date]
              </p> */}

              <p>
                Welcome to Peoplehrsync (the &quot;Platform&quot; or
                &quot;App&quot;), an Employee Management System (EMS) and Human
                Resource Management System (HRMS) owned and operated by Pirnav
                Software Solutions Pvt. Ltd. (&quot;Company,&quot;
                &quot;we,&quot; &quot;us,&quot; or &quot;our&quot;), a company
                incorporated under the Companies Act, 2013, having its
                registered office at [Insert Street Address], Hyderabad,
                Telangana, India.
              </p>

              <p>
                By downloading, accessing, registering for, or using the
                Peoplehrsync mobile application (Android/iOS), web portal, or
                website (peoplehrsync.com) (collectively, the
                &quot;Services&quot;), you (&quot;User,&quot; &quot;Client,&quot;
                or &quot;you&quot;) agree to be bound by these Terms and
                Conditions (&quot;Terms&quot;) and the Data Processing Addendum
                (&quot;DPA&quot;) attached hereto as Schedule A. If you accept
                these Terms on behalf of a company or organization (&quot;Client
                Organization&quot;), you represent and warrant that you have
                full legal authority to bind that entity to these Terms.
              </p>
            </section>

            {/* 1. SCOPE OF SERVICES & PLATFORM MODULES */}
            <section className="privacy-policy-doc-section">
              <h2>1. SCOPE OF SERVICES &amp; PLATFORM MODULES</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>1.1 SaaS License</h3>
                <p>
                  Subject to compliance with these Terms and timely payment of
                  applicable fees, Pirnav Software Solutions Pvt. Ltd. grants
                  the Client Organization a limited, non-exclusive,
                  non-transferable, revocable license to access and use the
                  Platform during the active Subscription Term solely for
                  internal human resource and workforce management operations.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>1.2 Included Modules</h3>
                <p>
                  Depending on the subscribed tier, the Services include the
                  following modules:
                </p>
                <ul>
                  <li>
                    <strong>Core HR &amp; Employee Directory:</strong>{" "}
                    Onboarding, digital employee profiles, document repository,
                    department/role hierarchies, and asset allocation.
                  </li>
                  <li>
                    <strong>Attendance &amp; Shift Management:</strong>{" "}
                    Web/mobile check-in and check-out, shift rosters, overtime
                    calculation, and holiday calendars.
                  </li>
                  <li>
                    <strong>Geofencing &amp; Field Location Tracking:</strong>{" "}
                    GPS-based punch verification, geofenced work zones, and live
                    background location/route tracking during active work shifts
                    (where enabled by the Client Organization).
                  </li>
                  <li>
                    <strong>
                      Biometric &amp; Facial Recognition Attendance:
                    </strong>{" "}
                    Selfie-based attendance verification and third-party
                    biometric device integrations.
                  </li>
                  <li>
                    <strong>Leave &amp; Expense Management:</strong> Leave
                    policy configuration, leave accrual/approval workflows, and
                    employee travel/expense reimbursement claims.
                  </li>
                  <li>
                    <strong>Payroll &amp; Statutory Compliance:</strong> Salary
                    structure setup, automated payslip generation, tax
                    declarations (TDS), and statutory deduction calculations
                    (PF, ESI, PT, LWF) based on Client-configured inputs.
                  </li>
                  <li>
                    <strong>Tasks, Performance &amp; Announcements:</strong>{" "}
                    Task assignments, timesheets, appraisal/KPI tracking, and
                    internal company notices.
                  </li>
                </ul>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>1.3 Platform Updates</h3>
                <p>
                  We may periodically update, enhance, or modify features to
                  improve performance, security, or regulatory compliance,
                  provided such updates do not materially reduce core subscribed
                  functionality during an active paid term.
                </p>
              </div>
            </section>

            {/* 2. USER ACCOUNTS, ROLES & SECURITY */}
            <section className="privacy-policy-doc-section">
              <h2>2. USER ACCOUNTS, ROLES &amp; SECURITY</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>2.1 Role-Based Access</h3>
                <p>
                  The Platform operates on role-based permissions configured by
                  the Client Organization, including Super Admins, HR Admins,
                  Managers, and Employees (&quot;End Users&quot;).
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>2.2 Credential Security</h3>
                <p>
                  Users must provide accurate registration details and maintain
                  strict confidentiality over passwords, PINs, and OTPs. Account
                  sharing is strictly prohibited. You must notify us immediately
                  at{" "}
                  <a href="mailto:contact@peoplehrsync.com">
                    contact@peoplehrsync.com
                  </a>{" "}
                  upon suspecting any unauthorized account access.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>2.3 Admin Actions</h3>
                <p>
                  Pirnav Software Solutions Pvt. Ltd. is not liable for actions
                  taken by the Client Organization&apos;s Admins, including role
                  changes, data edits, approvals, or account deactivations.
                </p>
              </div>
            </section>

            {/* 3. CLIENT ORGANIZATION OBLIGATIONS & LEGAL COMPLIANCE */}
            <section className="privacy-policy-doc-section">
              <h2>3. CLIENT ORGANIZATION OBLIGATIONS &amp; LEGAL COMPLIANCE</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>3.1 Data Fiduciary Responsibility</h3>
                <p>
                  Under the Digital Personal Data Protection Act, 2023 (DPDPA)
                  and the Information Technology Act, 2000, the Client
                  Organization acts as the Data Fiduciary (Controller) and
                  Pirnav Software Solutions Pvt. Ltd. acts as the Data Processor
                  with respect to employee personal data, as further governed by
                  Schedule A (Data Processing Addendum).
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>3.2 Employee Consent &amp; Notice</h3>
                <p>
                  The Client Organization warrants that it has provided clear
                  privacy notices and obtained valid, documented consent from
                  all End Users before collecting or processing personal data,
                  government IDs (e.g., PAN, Aadhaar), bank details, facial
                  photographs, or real-time/background GPS location data.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>3.3 Labor &amp; Tax Compliance</h3>
                <p>
                  The Platform provides automated calculation tools based on
                  rules configured by the Client Organization. The Client
                  Organization remains solely responsible for verifying the
                  accuracy of payroll runs, statutory filings (EPF, ESIC, PT,
                  TDS), and compliance with applicable central and state labor
                  laws.
                </p>
              </div>
            </section>

            {/* 4. DEVICE PERMISSIONS & USER CONTENT */}
            <section className="privacy-policy-doc-section">
              <h2>4. DEVICE PERMISSIONS &amp; USER CONTENT</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>4.1 Device Permissions</h3>
                <p>
                  To use specific mobile features, End Users may be prompted to
                  grant permissions for:
                </p>
                <ul>
                  <li>
                    <strong>Location (Foreground &amp; Background):</strong>{" "}
                    Used strictly during active shift hours or check-in/check-out
                    events to verify geofence compliance or field travel routes.
                  </li>
                  <li>
                    <strong>Camera &amp; Storage:</strong> Used for capturing
                    live attendance selfies, uploading KYC/employment documents,
                    and submitting expense receipts.
                  </li>
                  <li>
                    <strong>Push Notifications:</strong> Used for shift
                    reminders, approval alerts, and company announcements.
                  </li>
                </ul>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>4.2 User Content Ownership</h3>
                <p>
                  The Client Organization and End Users retain all ownership
                  rights to data, photos, and documents uploaded to the Platform
                  (&quot;Client Data&quot;). You grant Pirnav Software Solutions
                  Pvt. Ltd. a limited license to host, process, back up, and
                  transmit Client Data solely to deliver and support the
                  Services.
                </p>
              </div>
            </section>

            {/* 5. ACCEPTABLE USE POLICY */}
            <section className="privacy-policy-doc-section">
              <h2>5. ACCEPTABLE USE POLICY</h2>

              <p>Users and Client Organizations shall not:</p>

              <ul>
                <li>
                  Use the Services for any unlawful, fraudulent, or unauthorized
                  purpose;
                </li>
                <li>
                  Use mock-location apps, GPS spoofers, emulators, or
                  manipulated images to falsify attendance or location logs;
                </li>
                <li>
                  Reverse engineer, decompile, disassemble, scrape, or attempt
                  to extract source code or underlying algorithms of the App;
                </li>
                <li>
                  Upload malware, viruses, or harmful code, or attempt to breach
                  Platform security or access another organization&apos;s tenant
                  data;
                </li>
                <li>
                  Sub-license, resell, rent, lease, or commercially exploit the
                  Services to third parties without an authorized reseller
                  agreement.
                </li>
              </ul>
            </section>

            {/* 6. COMMERCIAL TERMS: TRIALS, SUBSCRIPTIONS, BILLING & REFUNDS */}
            <section className="privacy-policy-doc-section">
              <h2>
                6. COMMERCIAL TERMS: TRIALS, SUBSCRIPTIONS, BILLING &amp; REFUNDS
              </h2>

              <div className="privacy-policy-doc-subsection">
                <h3>6.1 Free Trial / Demo Access</h3>
                <p>
                  We may offer a limited-period Free Trial or sandbox demo for
                  15days. During a Free Trial, the Services are provided
                  &quot;as-is&quot; without SLA guarantees, and we reserve the
                  right to restrict features, user limits, or trial duration at
                  our discretion.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>6.2 Subscription Plans &amp; User Seats</h3>
                <p>
                  Paid subscriptions are billed based on the selected plan tier
                  and the number of active employee seats provisioned per billing
                  cycle (monthly, quarterly, or annual) as specified in the
                  applicable Order Form or invoice. Additional employee seats
                  added mid-cycle will be billed on a pro-rata basis.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>6.3 Fees &amp; Taxes</h3>
                <p>
                  All subscription fees are quoted in Indian Rupees (INR) unless
                  agreed otherwise in writing and are exclusive of Goods and
                  Services Tax (GST) and any other applicable statutory taxes,
                  which shall be borne by the Client Organization.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>6.4 Payment Terms &amp; Late Fees</h3>
                <p>
                  Invoices are payable within 30 days from the invoice date.
                  Overdue undisputed amounts may attract interest at 1.5% per
                  month (or the maximum rate permitted by Indian law) and may
                  result in temporary suspension of Platform access after 7
                  days&apos; written notice.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>6.5 Auto-Renewal</h3>
                <p>
                  Unless cancelled in writing at least 15 days prior to the end
                  of the current billing cycle, subscriptions automatically
                  renew for a successive term of equal duration at the
                  prevailing rates.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>6.6 No-Refund Policy</h3>
                <p>
                  All subscription fees paid are non-refundable and
                  non-cancellable once a billing cycle commences, including for
                  unused employee seats, partial months, or early termination by
                  the Client Organization, except where required by law or in
                  the event of an uncured material breach by Pirnav Software
                  Solutions Pvt. Ltd.
                </p>
              </div>
            </section>

            {/* 7. DATA PRIVACY, SECURITY & RETENTION */}
            <section className="privacy-policy-doc-section">
              <h2>7. DATA PRIVACY, SECURITY &amp; RETENTION</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>7.1 Privacy Policy &amp; DPA</h3>
                <p>
                  Personal data processing is governed by our{" "}
                  <Link to="/privacy-policy">Privacy-Policy</Link> and the Data
                  Processing Addendum (Schedule A), both incorporated herein by
                  reference.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>7.2 Security Safeguards</h3>
                <p>
                  We implement industry-standard technical and organizational
                  safeguards (encryption in transit and at rest, role-based
                  access controls, and audit logging) in compliance with the
                  Information Technology (Reasonable Security Practices and
                  Procedures and Sensitive Personal Data or Information) Rules,
                  2011, and the Digital Personal Data Protection Act, 2023.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>7.3 Data Export &amp; Deletion</h3>
                <p>
                  Upon subscription expiration or termination, the Client
                  Organization may export its Client Data in standard formats
                  (CSV/XLSX/PDF) within 30 days. After this retrieval window, we
                  will permanently purge Client Data from active production
                  servers within 60 days, except where retention is mandated by
                  applicable law.
                </p>
              </div>
            </section>

            {/* 8. INTELLECTUAL PROPERTY RIGHTS */}
            <section className="privacy-policy-doc-section">
              <h2>8. INTELLECTUAL PROPERTY RIGHTS</h2>

              <p>
                All intellectual property rights in the Peoplehrsync App, web
                platform, source code, databases, UI/UX designs, workflows,
                trademarks, and documentation belong exclusively to Pirnav
                Software Solutions Pvt. Ltd. Any feedback or feature suggestions
                provided by you may be used by us freely without obligation or
                compensation.
              </p>
            </section>

            {/* 9. THIRD-PARTY INTEGRATIONS & APP STORES */}
            <section className="privacy-policy-doc-section">
              <h2>9. THIRD-PARTY INTEGRATIONS &amp; APP STORES</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>9.1 Third-Party Services</h3>
                <p>
                  The Platform may integrate with third-party cloud
                  infrastructure, SMS/WhatsApp/email gateways, payment gateways,
                  or biometric hardware. Pirnav Software Solutions Pvt. Ltd. is
                  not responsible for outages or policy changes caused by
                  third-party providers.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>9.2 App Store Terms</h3>
                <p>
                  Where the App is downloaded via Google Play Store or Apple App
                  Store, these Terms are strictly between you and Pirnav
                  Software Solutions Pvt. Ltd., and not with Google LLC or Apple
                  Inc.
                </p>
              </div>
            </section>

            {/* 10. DISCLAIMER OF WARRANTIES */}
            <section className="privacy-policy-doc-section">
              <h2>10. DISCLAIMER OF WARRANTIES</h2>

              <p>
                To the fullest extent permitted under Indian law, the Services
                are provided on an &quot;AS IS&quot; and &quot;AS AVAILABLE&quot;
                basis. Pirnav Software Solutions Pvt. Ltd. disclaims all
                express, implied, or statutory warranties, including
                merchantability, fitness for a particular purpose, and
                non-infringement. We do not guarantee uninterrupted or
                error-free operation, nor do outputs from the Platform
                constitute legal, accounting, or tax advice.
              </p>
            </section>

            {/* 11. LIMITATION OF LIABILITY */}
            <section className="privacy-policy-doc-section">
              <h2>11. LIMITATION OF LIABILITY</h2>

              <p>To the maximum extent permitted by law:</p>

              <ul>
                <li>
                  <strong>No Consequential Damages:</strong> Neither party shall
                  be liable for any indirect, incidental, special, consequential,
                  or punitive damages, including loss of profits, business
                  interruption, or loss of goodwill.
                </li>
                <li>
                  <strong>Liability Cap:</strong> Pirnav Software Solutions Pvt.
                  Ltd.&apos;s total aggregate liability under or in connection
                  with these Terms shall not exceed the total subscription fees
                  actually paid by the Client Organization to us during the six
                  (6) months or twelve (12) months, as agreed in the Order Form
                  immediately preceding the event giving rise to the claim.
                </li>
              </ul>
            </section>

            {/* 12. INDEMNIFICATION */}
            <section className="privacy-policy-doc-section">
              <h2>12. INDEMNIFICATION</h2>

              <p>
                The Client Organization and User agree to indemnify, defend, and
                hold harmless Pirnav Software Solutions Pvt. Ltd., its directors,
                officers, and employees from and against all claims, penalties,
                damages, and legal costs arising out of: (a) breach of these
                Terms; (b) failure to obtain employee consents for
                GPS/biometric/personal data processing; or (c) non-compliance
                with applicable labor, payroll, or tax laws.
              </p>
            </section>

            {/* 13. SUSPENSION & TERMINATION */}
            <section className="privacy-policy-doc-section">
              <h2>13. SUSPENSION &amp; TERMINATION</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>13.1 Termination for Convenience</h3>
                <p>
                  Either party may terminate a subscription by giving written
                  notice at least 30 days prior to the end of the active
                  Subscription Term.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>13.2 Termination for Cause</h3>
                <p>
                  Either party may terminate immediately upon written notice if
                  the other party commits a material breach that remains uncured
                  for fifteen (15) days after written notice. We may suspend
                  access immediately without prior notice in cases of illegal
                  activity, security threats, or deliberate misuse.
                </p>
              </div>
            </section>

            {/* 14. GOVERNING LAW & DISPUTE RESOLUTION */}
            <section className="privacy-policy-doc-section">
              <h2>14. GOVERNING LAW &amp; DISPUTE RESOLUTION</h2>

              <div className="privacy-policy-doc-subsection">
                <h3>14.1 Governing Law</h3>
                <p>
                  These Terms shall be governed by and construed in accordance
                  with the laws of India.
                </p>
              </div>

              <div className="privacy-policy-doc-subsection">
                <h3>14.2 Arbitration &amp; Jurisdiction</h3>
                <p>
                  Any dispute, controversy, or claim arising out of or relating
                  to these Terms shall first be resolved amicably within thirty
                  (30) days of written notice. Failing amicable settlement, the
                  dispute shall be referred to and finally resolved by
                  arbitration under the Arbitration and Conciliation Act, 1996 by
                  a sole arbitrator mutually appointed by the parties. The seat
                  and venue of arbitration shall be Hyderabad, Telangana, India,
                  and the proceedings shall be conducted in English. Subject to
                  the foregoing arbitration clause, the courts in Hyderabad,
                  Telangana shall have exclusive jurisdiction.
                </p>
              </div>
            </section>

            {/* 15. GRIEVANCE OFFICER & CONTACT DETAILS */}
            <section className="privacy-policy-doc-section">
              <h2>15. GRIEVANCE OFFICER &amp; CONTACT DETAILS</h2>

              <p>
                Pursuant to the Information Technology Act, 2000 and the Digital
                Personal Data Protection Act, 2023, any grievances, legal
                notices, or queries regarding these Terms may be addressed to:
              </p>

              <div className="privacy-policy-doc-contact">
                <p>
                  <strong>Grievance Officer:</strong>
                </p>

                <p>
                  <strong>Company:</strong> Pirnav Software Solutions Pvt. Ltd.
                </p>

                <p>
                  <strong>Registered Address:</strong>
                </p>

                <p>
                  <strong>Email:</strong>{" "}
                  <a href="mailto:contact@peoplehrsync.com">
                    contact@peoplehrsync.com
                  </a>
                </p>
              </div>
            </section>
          </div>
        </article>
      </main>
    </div>
  );
};

export default TermsOfService;
