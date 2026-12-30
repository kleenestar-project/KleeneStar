![KleeneStar](https://raw.githubusercontent.com/kleenestar-project/.github/main/docs/assets/img/banner.png)

# KleeneStar Core Data Model

In today's digital work environment, information is both the most valuable asset and the greatest source of chaos. Knowledge is scattered across countless applications, data is stored in isolated silos, and workflows are fragmented, leading to inefficiencies, redundancies, and a loss of context. The **KleeneStar** platform is engineered to counteract this entropy by providing a unified, coherent, and semantically rich foundation for digital collaboration.

At the heart of this endeavor lies the **KleeneStar** Core Data Model. It is not merely a database schema but a comprehensive architectural philosophy for modeling, managing, and interconnecting digital information. Its design is guided by the principles of clarity, extensibility, and digital sovereignty. The primary objective is to create a system where the structure of information (`Class`, `Field`) is rigorously separated from its content (`Object`, `Value`). This fundamental separation enables a level of flexibility and automation that is impossible to achieve with rigid, monolithic application architectures.

By establishing clear contextual boundaries through `Workspaces`, facilitating reuse and consistency through inheritance, and making relationships between information first-class citizens (`ObjectRelation`), the model provides a robust framework. This framework is designed to grow and adapt to specific domain needs without sacrificing its core integrity. This document provides an exploration of this model, its components, and the advantages that arise from its design. It describes the model as it is built (`KleeneStar.Model`); what the concept foresees beyond that is marked as planned.

The **KleeneStar** Core Data Model is built upon several key architectural principles that work in concert to deliver a flexible and scalable system. Understanding these principles is essential to grasping the model's full potential.

- **Separation of Structure and Content:** The most critical principle is the strict division between the definition of an information type (`Class`, `Field`) and its concrete instance (`Object`, `Value`). This allows the system to understand the "shape" of data, enabling it to dynamically generate user interfaces, perform validation, and process information polymorphically.
- **Contextualization through Workspaces:** Information does not exist in a vacuum. `Workspaces` act as semantic containers that provide context, control access, and segregate data. This is fundamental for multi-tenancy, project-based collaboration, and organizing information in a way that mirrors human cognitive structures.
- **Explicit, Typed Relationships:** Instead of relying on implicit or simple foreign-key relationships, the model uses a dedicated `ObjectRelation` entity with a catalog of relation types (`ObjectRelationType`). This makes relationships first-class citizens, allowing them to be typed, described, and queried. The result is a rich knowledge graph, not just a collection of disconnected tables.
- **Granular, Non-Destructive History:** Changes of an object are captured as commits (`Commit`) that carry the changed attributes (`Change`) only. This delta-based approach ensures an auditable and storage-efficient history of every object, which is crucial for compliance, accountability, and collaborative workflows.
- **Structure as Data:** Classes, fields, workflows, forms and permissions are maintained in the web interface and stored in the database like the content. They travel between installations as the archive of a workspace ([transfer](../../KleeneStar.Core/docs/kleenestar.transfer.md)). Defining them in version-controlled files (JSON/YAML) is planned, not implemented.

The following diagram illustrates the interplay between these core components:

```
╔══════════════════════════════════════════════════════════════════════════════════════╗
║                             KleeneStar Core Data Model                               ║
╠══════════════════════════════════════════════════════════════════════════════════════╣
║                                                                                      ║
║         ┌──────────┐    ┌──────────┐    ┌──────┐                                     ║
║         │ Workflow │    │ Priority │    │ Form │                                     ║
║         └────┬─────┘    └────┬─────┘    └──┬───┘                                     ║
║              │ *             │ *           │ *                                       ║
║              └───────────────┼─────────────┘                                         ║
║                              │ 1                                                     ║
║    ┌───────────┐ 1       * ┌─▼─────┐ 1            * ┌───────┐                        ║
║    │ Workspace ◄───────────┤ Class ◄────────────────┤ Field │                        ║
║    └─────▲─────┘           └─▲─────┘                └───▲───┘                        ║
║          │ 1                 │ 1                        │ 1                          ║
║          └──────────────┐    │                          │                            ║
║                         │ *  │ *                        │ *                          ║
║  ┌────────────────┐ * ┌─┴────┴─┐ 1                  * ┌─┴─────┐                      ║
║  │ ObjectRelation ├───► Object ◄──────────────────────┤ Value │                      ║
║  └────────────────┘ 2 └─▲──▲──▲┘                      └───────┘                      ║
║                         │  │  │ 1                                                    ║
║            ┌────────────┘  │  └────────────┐                                         ║
║            │ *             │ *             │ *                                       ║
║       ┌────┴────┐     ┌────┴───┐    ┌──────┴─────┐       ┌─────────┐ 1   * ┌──────┐  ║
║       │ Comment │     │ Commit │    │ Attachment │       │ Insight ◄───────┤ View │  ║
║       └─────────┘     └────────┘    └────────────┘       └─────────┘       └──────┘  ║
║                                                                                      ║
╚══════════════════════════════════════════════════════════════════════════════════════╝
```

Explanation of relationships:
- **Workspace → Class:** A workspace can contain multiple class types (1:n).
- **Class → Field, Workflow, Priority, Form:** Each belongs to exactly one class (1:n); derived classes inherit them.
- **Object → Class:** Each instance is based on exactly one class (n:1).
- **Object → Workspace:** Each instance belongs to a workspace (n:1).
- **Object → Value:** An instance can have multiple object values (1:n).
- **Value → Field:** Each value is based on a definition (n:1).
- **Object → ObjectRelation:** Objects are connected by typed relations; the target may also be an address outside of the system (2:n).
- **Object → Object:** An object may have a parent, which forms the hierarchy (n:1).
- **Object → Comment / Commit / Attachment:** Additional metadata and content (1:n).
- **Insight → View:** An insight shows the result of a query across workspaces in tabs (`InsightView`); it stores no objects (1:n).

## Workspace - The Contextual Frame

A `Workspace` is far more than a simple folder or container. It represents a complete contextual boundary, a digital realm with its own set of users, configurations, and semantic rules. It provides the primary mechanism for data segregation and organization. For example, a workspace might represent a single project, a client account, a department's internal knowledge base, or a thematic research area. Everything within a workspace shares a common context, which makes information discovery intuitive and access control manageable.


|Attribute            |Type      |Description
|---------------------|----------|-----------------------------------------------
|`Id`                 |Guid      |Unique identifier
|`Key`                |String    |Unique short key, the prefix of the object keys
|`Name`               |String    |Name of the workspace
|`Description`        |Text      |Contextual description (editor document)
|`Icon`               |Image     |Icon in the interface
|`Categories`         |List      |Categories for grouping (`Category`)
|`State`              |Enum      |`Active` or `Archived`
|`InheritedId`        |Guid      |Workspace it derives from
|`Tenants`            |List      |Tenants it serves
|`OwnerId`            |Guid      |Owner of a personal workspace
|`Created`, `Updated` |Timestamp |Creation and last change

## Entity - The Abstract Information Object

The concept of an `Entity` is central to the model and is realized through two distinct forms: `Class` (the blueprint) and `Object` (the instance). This separation is analogous to classes and objects in object-oriented programming and is the key to the model's power and flexibility.

A `Class` is the formal, abstract definition of an information type. It specifies the structure, semantics, and rules that all its instances must follow. It defines which fields an object of its type will have, their data types, and their validation rules. Through inheritance (`InheritedId`), classes can form a hierarchy, allowing for the creation of specialized types that reuse and extend the properties of more general base types. This promotes consistency and reduces redundancy.

An `Object` is a concrete manifestation of a `Class`. It represents a tangible piece of information within the system, such as a task, a document, a contact, or any other domain-specific entity. Each object is assigned to exactly one `Workspace`, which defines its contextual environment, and it is an instance of exactly one `Class`, which determines its structural definition. The object contains core data like a title and content, while its deeper semantic meaning is derived from the associated `Value`.

## Attribute - The Semantic Extension

Attributes provide the mechanism for semantically enriching entities with custom metadata. This concept is also split into two parts: the definition (`Field`) and the instance (`Value`). This separation ensures that custom data is just as structured and validated as core data.

A `Field` is the blueprint for a piece of metadata. It defines the name, data type, validation rules, and UI-related properties of an attribute. A field belongs to one class; derived classes inherit it and may override its label, help and rules. This is the key to enabling users to extend the data model without altering the core database schema.

A `Value` is the concrete data point that links a `Field` to an `Object`. It holds the actual content for a specific attribute on a specific object instance. For example, if an object of class `Task` has a field `DueDate`, the `Value` entity would store the specific date for that task, linking the object id of the task to the field id of `DueDate`.

In many systems, relationships are merely implicit database foreign keys. The **KleeneStar** model elevates relationships to be `ObjectRelation` entities, which are first-class citizens. A relation connects a source object to a target object with a type of the catalog (e.g., "relates to", "duplicates", "blocks"). This approach transforms the collection of data into a true knowledge graph. It allows relationships themselves to have metadata (like a description or creator), to be queried directly, and to be visualized, enabling a much deeper understanding of how information is interconnected.

Traceability is not an afterthought but a core feature. Every change to an `Object` or its `Value`s is captured in a `Commit`. Instead of wastefully duplicating the entire object on each save, this model uses a delta-based approach. The `Commit` stores only the attributes that were changed, along with who made the change, when, and optionally why. This provides an efficient and auditable history, enabling features like comparing and restoring earlier states and searching former values ([commit](../../KleeneStar.Core/docs/kleenestar.commit.md)).

Access control is handled through grants (`PermissionAssignment`). A grant gives a holder - a group, an organization, or an account - a policy, a bundle of permissions, on a workspace, a class or an insight. Grants only allow: there are no deny rules. A single object is protected by its security level, which names the groups that may see it. Grants on a single object or field, and deny rules, are planned, not implemented.

## System-Level Features

The architecture of the **KleeneStar** data model is designed for more than just the mere storage and structuring of data. Rather, the underlying design decisions, particularly the strict separation of structure and content, enable a range of higher-level, system-wide functionalities. These features extend beyond pure data management and form the basis for the automation, maintainability, and dynamic adaptability of the entire platform. The following sections describe how the data model directly contributes to the realization of these powerful system capabilities.

A key benefit of the strict separation of structure and content is the ability to automatically generate user interfaces. The platform can read the `Class` and `Field` definitions and dynamically construct forms and views for creating, editing, and displaying objects. A `Field` of type `Date` becomes a date picker, a `Selection` becomes a searchable selection, and required fields are checked when the form is submitted. This dramatically accelerates development and ensures that the UI is always in sync with the data model.

The structure is content of the database like the objects themselves: `Class` definitions, workflows, forms and grants are maintained in the web interface, recorded in the audit log, and exported and imported with their workspace. Plugins extend the platform by object kinds, renderers, workflow rules and workspace templates written in code; a workspace template creates classes with everything that belongs to them. Definitions in human-readable files under version control, deployed by a CI/CD pipeline, are planned, not implemented.

## Conclusion

The **KleeneStar** Core Data Model is purposefully crafted as more than a conventional schema. It serves as a strategic foundation for building information systems that are adaptable, scalable, and maintainable over time. By formalizing key concepts such as `ObjectRelation`, `Commit`, and `PermissionAssignment`, and by enforcing a strict separation between structure and content, the model enables systems to capture not just data, but its semantics, context, and evolution. This design helps prevent digital fragmentation, promotes structured collaboration, and lays the groundwork for advanced knowledge management solutions.
