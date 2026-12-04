namespace AllTech.Shared.Enums;

public enum OrganizationStatus
{
    Active = 0,
    Suspended = 1,
    Closed = 2
}

public enum LegalEntityType
{
    SoleProprietorship = 0,
    PrivateLimitedCompany = 1,
    ShareCompany = 2,
    Partnership = 3,
    PublicEnterprise = 4,
    NonGovernmentalOrganization = 5,
    Other = 6
}

public enum MerchantStatus
{
    Draft = 0,
    Submitted = 1,
    UnderReview = 2,
    Remediation = 3,
    Approved = 4,
    Active = 5,
    Restricted = 6,
    Suspended = 7,
    Rejected = 8,
    Closed = 9
}

public enum MerchantRiskTier
{
    Low = 0,
    Standard = 1,
    Elevated = 2,
    High = 3
}

public enum MerchantHierarchyRelationship
{
    SubMerchant = 0,
    Marketplace = 1,
    Platform = 2
}

public enum MerchantUserStatus
{
    Invited = 0,
    Active = 1,
    Locked = 2,
    Disabled = 3
}

public enum MerchantUserRole
{
    Owner = 0,
    Finance = 1,
    Developer = 2,
    Support = 3
}

public enum MerchantApplicationType
{
    New = 0,
    Update = 1,
    Reactivation = 2
}

public enum MerchantApplicationStatus
{
    Draft = 0,
    Submitted = 1,
    UnderReview = 2,
    Remediation = 3,
    Approved = 4,
    Rejected = 5
}

public enum MerchantDocumentStatus
{
    Pending = 0,
    Verified = 1,
    Rejected = 2,
    Expired = 3
}

public enum ComplianceReviewType
{
    Kyb = 0,
    Periodic = 1,
    Triggered = 2,
    Aml = 3,
    Sanctions = 4
}

public enum ComplianceReviewOutcome
{
    Approve = 0,
    Reject = 1,
    Remediate = 2,
    Escalate = 3
}

public enum MerchantLimitType
{
    PerTxn = 0,
    Daily = 1,
    Monthly = 2,
    Velocity = 3
}

public enum MerchantIntegrationStatus
{
    PendingConfiguration = 0,
    Active = 1,
    Inactive = 2,
    Suspended = 3
}

public enum SettlementAccountStatus
{
    PendingVerification = 0,
    Verified = 1,
    Rejected = 2,
    Suspended = 3
}

public enum MerchantKybState
{
    NotSubmitted = 0,
    UnderReview = 1,
    RemediationRequired = 2,
    Verified = 3
}

public enum DocumentVerificationVerdict
{
    Verified = 0,
    Rejected = 1
}
