# Feature Specification: User Registration and Authentication

**Feature Branch**: `001-user-auth` (current branch)

**Created**: 2026-12-07

**Status**: Draft

**Input**: Define account registration, sign-in, secure sign-out, and access to a basic signed-in landing page for DocFlow.

## Clarifications

### Session 2026-12-07

- Q: What access should a DocFlow account get before the user proves they control the email address they registered with? → A: Allow immediate sign-in to the authenticated landing page. Require proof of email ownership before granting email-based workspace or document access. Deliver the verification workflow in a subsequent feature before public production release.
- Q: What should DocFlow show after a valid registration submission when the email address is already registered? → A: Return the same neutral public response, HTTP status code, and sign-in prompt for valid new and duplicate submissions. Create an account only for a new email address and preserve existing credentials.
- Q: What password policy should DocFlow enforce when someone registers? → A: Require at least 15 characters, accept passwords up to at least 64 characters and allow spaces, and reject common or known-compromised passwords. Require no character mix. Support password managers and paste, protect passwords in transit, and store only securely salted, one-way password hashes.
- Q: How should DocFlow respond after repeated failed sign-in attempts for the same email address? → A: Pause sign-in for five minutes after five failed attempts within 15 minutes for the same normalized email address. Apply the same behavior and generic retry guidance to registered and unregistered addresses. Attempts during the pause do not extend it. Reset the failure counter after successful authentication or when the pause ends.
- Q: When should DocFlow require users to sign in again if they leave a session open? → A: Use configurable defaults of 30 minutes of inactivity and eight hours from successful sign-in, whichever comes first. Meaningful authenticated activity resets only the inactivity timer. Background polling does not reset it. Sign-out immediately invalidates the current session, and expired or invalidated sessions cannot authorize further protected requests.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Register an account (Priority: P1)

As a new DocFlow user, I want to register with my name, email address, and password so I can set up my own account.

**Why this priority**: Self-service registration lets individuals and small teams start using DocFlow.

**Independent Test**: Submit valid details for a new email address and verify that exactly one account is created and sign-in is offered. Compare the public response with a valid duplicate submission.

**Acceptance Scenarios**:

1. A visitor submits a nonblank name, an unused email address in a valid format, and a password that meets the displayed requirements. DocFlow creates one account and offers sign-in in a neutral response without claiming that an account was created.
2. A visitor submits details using an email already registered, including a variant with different letter case or surrounding whitespace. For an otherwise valid submission, DocFlow preserves the existing account and credentials and creates no additional account. It returns the same public response, HTTP status code, and sign-in prompt as for a valid new registration.
3. A visitor omits any required field, enters a whitespace-only name, enters a malformed email, or enters a password that fails a displayed requirement. DocFlow identifies the affected fields and explains how to correct them without displaying the submitted password. No account is created, and the visitor can retry.
4. A visitor submits an otherwise acceptable 15-character password or a 64-character passphrase containing spaces without a required character mix. DocFlow accepts both. It rejects a 14-character password and a known common or compromised password that meets the length requirement, and asks the visitor to choose a different password.
5. A visitor uses a password manager or pastes a password into the registration or sign-in form. The form accepts the supplied value and applies its usual validation.
6. Credential handling checks verify protected transport, securely salted one-way hashes, and absence of plaintext passwords in storage, source control, feedback, and logs.

### User Story 2 - Sign in and access DocFlow (Priority: P1)

As a registered user, I want to sign in so I can reach the private landing page.

**Why this priority**: The landing page gives users a starting point after they have signed in with their account credentials.

**Independent Test**: Use an existing account to sign in and check that the authenticated landing page is accessible while signed in.

**Acceptance Scenarios**:

1. A registered user submits their email address and correct password. DocFlow signs them in and opens the authenticated landing page with a sign-out action without requiring email ownership verification. Email case and surrounding whitespace yield the same sign-in result.
2. A visitor submits a registered email with an incorrect password or an unregistered email with an otherwise valid submission. Both attempts receive the same user-facing message prompting a credential check. The visitor stays signed out and can retry subject to the sign-in attempt limit.
3. A visitor omits an email or password or enters a malformed email. DocFlow identifies the affected fields and lets the visitor correct them.
4. A visitor opens the authenticated landing page directly or attempts a protected action while signed out. DocFlow denies access without returning protected content or performing the action and offers sign-in.
5. A visitor makes five failed sign-in attempts within 15 minutes for the same email address, including variants with different case or surrounding whitespace. DocFlow pauses further attempts for five minutes and gives the same generic retry guidance for registered and unregistered addresses.
6. A retry during the pause grants no session, even with the correct password, and leaves the pause end time intact. When the pause ends, the failure counter resets and the correct password can start a session. Successful sign-in before the limit is reached also resets the failure counter. Failures outside the 15-minute window do not count toward the limit.

### User Story 3 - End or resume access (Priority: P1)

As a signed-in user, I want my access to end when I sign out or my session expires so I can protect my account on a shared device.

**Why this priority**: A session must stop granting access when it ends.

**Independent Test**: Start with a signed-in account. Test sign-out and expiration in separate sessions and attempt to reopen the protected page after each.

**Acceptance Scenarios**:

1. A signed-in user selects sign out. DocFlow immediately invalidates the current session on the server and returns the user to a public sign-in screen. Any subsequent request using the ended session is denied access to protected content and actions. A separate valid session for the same account remains active.
2. After signing out, the user refreshes the authenticated landing page, returns via browser history, or returns to a tab that shared the ended session. DocFlow requires sign-in before showing any protected content or allowing protected actions.
3. With the default timeouts, a session with no user-initiated authenticated activity expires at 30 minutes even if background polling continues. A user-initiated protected page load or action before expiration restarts the inactivity timer. Continued activity cannot keep the session valid at or past eight hours from sign-in.
4. After either timeout is reached, DocFlow denies the next protected request, explains that the session ended, and offers sign-in. Returning to the page after expiration also requires sign-in before displaying protected content. Valid credentials start a new session and reopen the authenticated landing page. Changing the configured timeouts changes the corresponding expiration boundaries.

### Edge Cases

- Repeated or simultaneous registration attempts for the same email address result in at most one account. A later attempt leaves the existing account and its credentials intact.
- An otherwise valid registration that cannot be completed shows a retry message without reporting success or leaving an incomplete account.
- An interruption during sign-in shows a retry message and leaves the visitor signed out.
- When a session ends while the authenticated landing page is open, reopening or returning to that page requires sign-in before protected content is displayed. The next protected request also requires sign-in.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: DocFlow MUST allow visitors to register with a name, email address, and password. DocFlow MUST create an account for a valid new registration and offer sign-in through a neutral response without claiming account creation.
- **FR-002**: DocFlow MUST require all three registration fields, reject whitespace-only names and malformed email addresses, and enforce the password rules presented before submission.
- **FR-003**: DocFlow MUST allow at most one account per email address, ignoring letter case and surrounding whitespace for registration and sign-in. A duplicate submission MUST preserve the existing account and credentials. Valid new and duplicate submissions MUST return the same public response, HTTP status code, and sign-in prompt.
- **FR-004**: When sign-in attempts are allowed, DocFlow MUST authenticate visitors using their registered email address and correct password and open the authenticated landing page after successful sign-in without requiring proof of email ownership.
- **FR-005**: DocFlow MUST identify missing or invalid fields with corrective feedback. A sign-in with an unknown email or wrong password MUST show the same credential-check message and leave the visitor signed out.
- **FR-006**: DocFlow MUST enforce authentication and authorization on the server for every protected page and action, including direct access attempts. Requests without a valid session MUST be denied without returning protected information or performing a protected action. DocFlow MUST direct signed-out users to sign in.
- **FR-007**: DocFlow MUST provide a basic authenticated landing page with a sign-out action. Sign-out MUST immediately invalidate the current session on the server and return the user to a public sign-in screen. After sign-out, refresh, browser history, and returning to a tab that shared the ended session MUST require sign-in before showing protected content or allowing protected actions.
- **FR-008**: DocFlow MUST expire authenticated sessions on the server after 30 minutes of inactivity or eight hours from successful sign-in by default, whichever occurs first. Both limits MUST be configurable. User-initiated authenticated activity, such as opening a protected page or performing a protected action, MUST reset only the inactivity timer. Background polling MUST leave both timers unchanged. On a protected access attempt after expiration, DocFlow MUST explain that the session ended and require successful sign-in before restoring access.
- **FR-009**: Registration and sign-in failures MUST provide a corrective action or a retry option. Passwords and sensitive diagnostic details MUST be kept out of feedback and logs. Failed operations MUST preserve existing account data.
- **FR-010**: DocFlow MUST require passwords of at least 15 characters, support passwords up to at least 64 characters, allow spaces, and impose no character-mix requirements. It MUST reject common or known-compromised passwords at registration and ask the visitor to choose a different password.
- **FR-011**: Registration and sign-in MUST support password managers and pasted passwords. DocFlow MUST protect passwords in transit, store only securely salted, one-way password hashes, and keep passwords out of source control.
- **FR-012**: After five failed credential checks within 15 minutes for the same email address, ignoring letter case and surrounding whitespace, DocFlow MUST pause further sign-in attempts for that address for five minutes. It MUST apply the same limit and generic retry guidance to registered and unregistered addresses. Attempts during the pause MUST leave its end time intact. The failure counter MUST reset after successful authentication or when the pause ends.

### Key Entities *(include if feature involves data)*

- **User account**: A person's name, unique sign-in email address, and a securely salted, one-way password hash. The email address is an unverified sign-in identifier in this feature.
- **Authenticated session**: A signed-in period for one account, measured from successful sign-in and the most recent user-initiated authenticated activity. It ends on sign-out or when either timeout is reached.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Each acceptance run for a valid new registration produces exactly one account, and the registered credentials can be used to reach the authenticated landing page.
- **SC-002**: All invalid-input cases provide corrective feedback and create zero accounts or authenticated sessions for the failed attempt, as applicable. Valid duplicate attempts preserve the existing account and credentials. Tests comparing valid new and duplicate submissions verify identical public responses, HTTP status codes, and sign-in prompts.
- **SC-003**: Both credential failure cases show the same actionable message and grant zero protected access.
- **SC-004**: Protected-access checks deny every request without a valid session, including requests using an invalidated or expired session. Browser refresh, history, and tab-return checks after sign-out display no protected content. Expiration checks cover both configured boundaries, user-initiated activity, background polling, and access restored by a new sign-in.
- **SC-005**: Registration and sign-in checks verify password length boundaries, spaces, screening, password-manager use, and paste support where applicable. Credential handling checks verify protected transport, salted one-way hashes, and absence of plaintext passwords in storage, source control, feedback, and logs.
- **SC-006**: Sign-in checks verify the five-failure threshold, the 15-minute counting window, the five-minute pause, equivalent behavior for registered and unregistered addresses, and both failure counter reset conditions.

## Assumptions

- Registration is self-service and followed by a separate sign-in. An unverified email address provides no proof of ownership. DocFlow must verify email ownership before granting workspace or document access based on that address. The verification workflow is a subsequent feature required before public production release.
- The account's email address is its sign-in identifier. Sign-out applies to the current session.
- Password screening must remain lightweight and proportional to DocFlow's scope. Planning will select the mechanisms for password screening and protection, sign-in attempt limiting, and session expiration and invalidation.
- Workspace management, document management, social login, MFA, and password recovery are outside this feature.
