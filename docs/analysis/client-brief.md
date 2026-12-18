# Client brief — full story (v2, 2026-12-17)

> Source: the client's message of 2026-12-17, kept word for word. This brief **replaces the scope** behind
> `requirements-draft.md` v0.1, which described an internal (single-company) design request tool.
> v0.1 must be revised against this brief.

## Client's words (verbatim)

The interior design and fit-out industry involves multiple stakeholders, including clients, interior designers, design companies, consultants, contractors, suppliers, manufacturers, logistics providers, and maintenance service providers.
All of these could be a users of the system and the one user could have multi roles
Each stakeholder plays a different role throughout the project lifecycle. However, project information, communication, designs, quotations, contracts, purchases, and financial records.
The system aims to establish a unified digital ecosystem for the interior design and fit-out industry, connecting all stakeholders and managing the entire project lifecycle, from the initial client requirements to project delivery, warranty, and maintenance.

The platform will act as a centralized environment where individuals and organizations can manage their internal business operations, collaborate with external stakeholders, purchase products, offer services, and execute projects.

The system is not intended to replace professional design software such as AutoCAD, Revit, SketchUp, or 3ds Max. Instead, it will connect design outputs with business, operational, commercial, and financial processes.

**Chapter 1**
A user joins the platform by creating an account.

An organization our freelancer can register and operate under one or multiple business activities, such as interior design, consultancy, contracting, manufacturing, material supply, furniture retail, logistics, or maintenance.

Each organization has its own independent workspace, where it can manage its employees, departments, branches, customers, projects, products, services, financial records, and permissions.

Organizations can also publish their business profiles, portfolios, products, and services on the platform's marketplace.

A single user can belong to multiple organizations and participate in multiple projects with different roles and permissions or it could be a freelancer

**Chapter 2 - Creating a Project**
A client wants to design, renovate, furnish, or develop a property.

The client creates a project and provides information about:
- Property type and location.
- Property dimensions and available spaces.
- Project requirements.
- Preferred design styles.
- Expected budget.
- Expected completion date.
- Reference images and documents.
- Required products and services.

**Phase 1 direction**
The phase 1 should be include the client that request the service
the assign in phase 1 will be from the admin and will assign to freelancer
so phase 1 will be freelancer only

## Client answers — Phase 1 (session 3, 2026-12-17)

| # | Question | Client's answer (short) |
|---|---|---|
| 1 | Roles | Admin = platform. Client is **only** a client. Freelancers (and later organizations) can hold **several roles**; a freelancer cannot be a client. Roles mean the type of work: a client requests **design + implementation**; it goes to a **designer**, and when the design is finished it is assigned to an **implementer**. If one freelancer has both roles, they do both. |
| 2 | How freelancers join | In Phase 1, by the admin. |
| 3 | Admin | Platform team, several admins. |
| 4 | Sign-up methods | All (email, mobile + OTP, Google, Apple). |
| 5 | Project vs services | One project has **more than one service**. |
| 6 | Service catalog | PM proposes the initial services; the admin can add new ones and stop old ones. |
| 7 | Chapter 2 project fields | All needed in Phase 1. |
| 8 | Freelancer accept/decline | Yes. |
| 9 | Quotation | Not in Phase 1. |
| 10 | Work steps | PM to recommend. |
| 11 | Deliverables | Uploaded files and links. |
| 12 | Chat | Yes. |
| 13 | Payments | Outside the platform in Phase 1. |
| 14 | Platforms | Web for all roles; mobile app for clients. |
| 15 | Language / market | Arabic and English; KSA; SAR. |
| 16 | Ratings | Yes. |
| 17 | More chapters | Later. |

## PM understanding (to be confirmed — not agreed yet)

- **Long-term vision:** a multi-stakeholder platform (marketplace + organization workspaces + project lifecycle
  through delivery, warranty and maintenance). One user can hold several roles and belong to several organizations.
- **Phase 1 (proposed):** a client creates a project / service request (Chapter 2 fields); a platform admin
  assigns it to a **freelancer**; the request is tracked to completion.
- **Out of Phase 1 (proposed):** organizations and their workspaces (employees, departments, branches),
  marketplace, products and purchasing, contractors/suppliers/manufacturers/logistics/maintenance roles,
  contracts and financial records — unless the client says otherwise.
- **Architecture note:** Phase 1 should not block the later model (multi-role users, organizations,
  multiple business activities).
