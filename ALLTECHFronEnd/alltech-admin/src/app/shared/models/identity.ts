export type UserType = 'Staff' | 'Merchant' | 'Developer' | 'System' | 'Organization';

export type UserStatus = 'Pending' | 'Active' | 'Suspended' | 'Deactivated';

export interface User {
  id: string;
  phone: string;
  email: string | null;
  fullName: string;
  type: UserType;
  status: UserStatus;
  createdAtUtc: string;
  createdByUserId: string | null;
  lastLoginAtUtc: string | null;
  mustChangePassword: boolean;
  roleIds: string[];
  mfaEnabled?: boolean;
}

export interface RoleDto {
  id: string;
  name: string;
  description: string | null;
  isSystem: boolean;
  userCount: number;
  permissionIds: string[];
  scope?: string;
  code?: string;
}

export interface PermissionDto {
  id: string;
  code: string;
  module: string;
  description: string;
  isSystem: boolean;
}

export interface UserDetail extends User {
  lastLoginIp: string | null;
  roles: RoleDto[];
  permissions: string[];
}

export interface PagedResult<T> {
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  items: T[];
}

export interface AuthSession {
  accessToken: string;
  user: User;
  roles: string[];
  permissions: string[];
  demo: boolean;
  /** Absolute expiry (ms since epoch) decoded from the JWT; absent for tokens without exp. */
  expiresAt?: number;
  /** Policy requires this account to set up two-factor authentication before anything else. */
  mfaSetupRequired?: boolean;
}

export interface MfaStatus {
  enabled: boolean;
  enabledAtUtc: string | null;
  recoveryCodesRemaining: number;
  required: boolean;
}

export interface MfaSetup {
  secretKey: string;
  otpAuthUri: string;
}

export interface MfaRecoveryCodes {
  recoveryCodes: string[];
}

export interface ApiProblem {
  code?: string;
  message?: string;
  detail?: string;
}