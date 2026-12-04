export interface LoginRequestDto {
  readonly email: string;
  readonly password: string;
}

export interface RegisterRequestDto extends LoginRequestDto {
  readonly firstName: string;
  readonly lastName: string;
  readonly confirmPassword: string;
}

export interface SessionUser {
  readonly userId: number;
  readonly email: string;
  readonly firstName: string;
  readonly lastName: string;
  readonly roles: readonly string[];
}

export interface AuthResponseDto extends SessionUser {
  readonly token: string;
  readonly expiresAt: string;
}

export interface UserProfileDto {
  readonly id: number;
  readonly firstName: string;
  readonly lastName: string;
  readonly email: string;
  readonly roles: readonly string[];
  readonly createdAt: string;
}

export interface UpdateUserProfileDto {
  readonly firstName: string;
  readonly lastName: string;
}

export interface ChangePasswordDto {
  readonly currentPassword: string;
  readonly newPassword: string;
  readonly confirmNewPassword: string;
}

export interface ChangePasswordResponseDto {
  readonly message: string;
}

export interface AuthSession {
  readonly user: SessionUser;
  readonly token: string;
  readonly expiresAt: number;
}

export const CUSTOMER_ROLES = ['Customer'] as const;
export const STAFF_ROLES = ['Admin', 'StoreManager'] as const;
export type AuthRole = (typeof CUSTOMER_ROLES)[number] | (typeof STAFF_ROLES)[number];

export function hasAnyRole(roles: readonly string[], requiredRoles: readonly AuthRole[]): boolean {
  return requiredRoles.some((role) => roles.includes(role));
}
