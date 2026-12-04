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
}

export interface RoleDto {
  id: string;
  name: string;
  description: string | null;
  isSystem: boolean;
  userCount: number;
  permissionIds: string[];
}

export interface PermissionDto {
  id: string;
  code: string;
  module: string;
  description: string;
  isSystem: boolean;
}

export interface AuthSession {
  accessToken: string;
  user: User;
  roles: string[];
  permissions: string[];
  demo: boolean;
  /** Absolute expiry (ms since epoch) decoded from the JWT; absent for demo/tokens without exp. */
  expiresAt?: number;
}

export interface ApiProblem {
  code?: string;
  message?: string;
  detail?: string;
  title?: string;
  status?: number;
  errors?: Record<string, string[] | string>;
}