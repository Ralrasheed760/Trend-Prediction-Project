# 🚀 Trend Prediction & Analytics System: Technical Architecture & Development Journey

Welcome! This document provides a comprehensive breakdown of the architectural design, security protocols, database management, and AI microservice implementation developed for this project.

---

## 1. Architecture & Core Structure
* **Framework:** Built using C# on the .NET platform within Visual Studio, utilizing the **ASP.NET Core MVC** architectural pattern.
* **Engineering Decision:** The MVC pattern strictly separates concerns (Controllers for request handling, Models for data/business logic, and Views for UI rendering). This modular division ensures that team members can build their respective features on top of this core foundation without causing file conflicts or merge bottlenecks.
* **Directory Breakdown:**
  * `Controllers`: Contains primary controllers such as `AccountController` (authentication management), `DashboardController`, and `AdminDataSourcesController` (data source operations).
  * `Models`: Represents the structural schema and data entities.
  * `Views`: Built with **Razor** (combining HTML and C# for dynamic data rendering) and styled using **Bootstrap** for fully responsive layouts.
  * **Client-Side Validation:** Utilizes **JavaScript** and **jQuery Validation** to ensure immediate input verification in the browser before server submission.

---

## 2. Database Management & Safe Transactions
* **Database & ORM:** Integrated with the pre-designed SQL Server database (consisting of 15 essential tables) using **Entity Framework Core** via a **Database First** approach. This maps the existing database directly to C# classes while preserving the original schema integrity, eliminating manual SQL queries while maintaining direct read/write operations with SQL Server.
* **SQL Injection Protection:** Queries are executed using parameterized values via the ORM, fully securing the system against SQL Injection vulnerabilities.
* **Safe Deletion & Transactions:** 
  * Implemented database **Transactions** for cascading/related deletion operations (e.g., deleting a user along with their preferences).
  * **Architectural Decision:** Since automatic `Cascade Delete` is intentionally disabled at the database level to prevent accidental data loss, deletions are executed as an **All-or-Nothing** transaction. Either the user and all associated records are successfully deleted, or a complete `Rollback` is triggered if any error occurs, successfully eliminating orphaned or dangling data.

---

## 3. Security, Authentication & Session Management
* **Password Hashing:** Passwords are never stored in plain text; instead, they are secured using the `PasswordHasher` from ASP.NET Core Identity, leveraging the standardized **PBKDF2** algorithm with a unique cryptographic `Salt` per user (`One-Way Hashing`) to ensure security even in the event of a data breach.
* **Session & Claims Management:** Successful authentication issues an encrypted Cookie containing essential **Claims** (User ID, Name, Email, and Role as Admin/User) to track sessions without repeated queries.
* **Authorization:** Internal pages are secured using `[Authorize]` attributes, while admin panels are strictly restricted via `[Authorize(Roles = "Admin")]`.
* **Attack Mitigations:** All forms are protected against CSRF using **Anti-Forgery Tokens**, communication runs entirely over **HTTPS**, and login failure messages are unified for security.
* **Architectural Note on Identity:** While the technical stack references ASP.NET Core Identity, we selectively utilized its `PasswordHasher` and Cookie Authentication services rather than enforcing Identity's default schema, perfectly preserving the project's pre-designed `User` and `Admin` database tables.

---

## 4. AI & NLP Microservice (Keyword Validation & Semantic Matching)
* **Microservice Architecture:** Because the AI engine is written in **Python**, it was decoupled into an independent microservice powered by **FastAPI**, communicating with the .NET web application via a **REST API** (JSON format) using `HttpClient`.
* **Embedding Model:** Leverages the `sentence-transformers` library, specifically the `all-MiniLM-L6-v2` model for semantic vector comparisons.
* **Threshold Tuning & Calibration:** Extensive testing was performed using a dedicated test script with 23 valid and 23 invalid keywords across various thresholds:
  * A strict threshold of `0.70` rejected most valid terms.
  * A threshold of `0.40` was better but still dropped valid trends.
  * Final stabilization was achieved using an optimized threshold (`accept_threshold: 0.32` and `category_margin: 0.08`), yielding high precision—blocking out-of-scope/invalid inputs while successfully capturing valid domain trends.
* **Recent Advanced Updates:**
  * **Config-Driven Keywords:** Migrated keyword definitions and trend anchors out of the database into a centralized `validation_config.json` structured by `category_keywords` to strictly prevent cross-category contamination.
  * **Smart Spellchecking:** Integrated a `SpellChecker` module to catch typos (e.g., auto-correcting `PlatStation` to `playstation`) while permitting legitimate modern trends.
  * **Cross-Category Routing:** Automatically redirects users to the correct category with similarity metrics when a keyword is submitted under an improper domain.
  * **Strict Ambiguity Handling:** Immediate rejection of vague terms (`too_vague` like `Thing`, `Stuff`) and out-of-scope concepts (`out_of_scope`).

---

## 5. Messaging, Account Activation & Password Recovery
* **Token Generation:** Activation and password reset links rely on secure, cryptographically generated tokens produced via the **Data Protection API**.
* **Token Expiration:** Configured with a 24-hour validity window (intentionally structured to prevent timeout issues during intense development and system testing phases).
* **SMTP Dispatch:** Real-time email delivery is handled via .NET's built-in `System.Net.Mail` library over SMTP, with credentials securely stored within **User Secrets**.