import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from './api.service';
import { ApiResponse } from '../../shared/models/api-response';
import {
  MerchantUserDto,
  InviteMerchantUserRequest,
  MerchantUserRole,
  ValidateInvitationResponse,
  AcceptMerchantInviteRequest,
  UserPermissionsDto
} from '../../shared/models/merchant';

@Injectable({ providedIn: 'root' })
export class MerchantUserService {
  private readonly api = inject(ApiService);

  listUsers(): Observable<ApiResponse<MerchantUserDto[]>> {
    return this.api.get<MerchantUserDto[]>('merchants/me/users');
  }

  inviteUser(request: InviteMerchantUserRequest): Observable<ApiResponse<MerchantUserDto>> {
    return this.api.post<MerchantUserDto>('merchants/me/users/invite', request);
  }

  changeRole(userId: string, role: MerchantUserRole): Observable<ApiResponse<MerchantUserDto>> {
    return this.api.patch<MerchantUserDto>(`merchants/me/users/${userId}/role`, { role });
  }

  getUserPermissions(userId: string): Observable<ApiResponse<UserPermissionsDto>> {
    return this.api.get<UserPermissionsDto>(`merchants/me/users/${userId}/permissions`);
  }

  updatePermissions(userId: string, payload: { encryptedPermissions?: string; permissions?: string[] } | string): Observable<ApiResponse<MerchantUserDto>> {
    const body = typeof payload === 'string' ? { encryptedPermissions: payload } : payload;
    return this.api.patch<MerchantUserDto>(`merchants/me/users/${userId}/permissions`, body);
  }

  revokeUser(userId: string): Observable<ApiResponse<MerchantUserDto>> {
    return this.api.post<MerchantUserDto>(`merchants/me/users/${userId}/revoke`, {});
  }

  activateUser(userId: string): Observable<ApiResponse<MerchantUserDto>> {
    return this.api.post<MerchantUserDto>(`merchants/me/users/${userId}/activate`, {});
  }

  setDepartmentHead(userId: string): Observable<ApiResponse<MerchantUserDto>> {
    return this.api.put<MerchantUserDto>(`merchants/me/users/${userId}/set-head`, {});
  }

  validateInvitation(token: string): Observable<ApiResponse<ValidateInvitationResponse>> {
    return this.api.get<ValidateInvitationResponse>('merchants/invitations/validate', { token });
  }

  acceptInvitation(request: AcceptMerchantInviteRequest): Observable<ApiResponse<MerchantUserDto>> {
    return this.api.post<MerchantUserDto>('merchants/invitations/accept', request);
  }
}
