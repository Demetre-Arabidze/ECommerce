import { AuthSession } from './auth.models';

export const SESSION_KEY = 'nexora-auth';

export function parseSession(value: unknown): AuthSession | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    return null;
  }

  const data = value as Record<string, unknown>;
  const { userId, email, firstName, lastName, roles, token, expiresAt } = data;
  if (
    typeof userId !== 'number' ||
    !Number.isSafeInteger(userId) ||
    userId < 1 ||
    typeof email !== 'string' ||
    email.trim() === '' ||
    typeof firstName !== 'string' ||
    typeof lastName !== 'string' ||
    !Array.isArray(roles) ||
    !roles.every((role: unknown): role is string => typeof role === 'string' && role !== '') ||
    typeof token !== 'string' ||
    !/^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/.test(token) ||
    typeof expiresAt !== 'string' ||
    !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?(?:Z|[+-]\d{2}:\d{2})$/.test(expiresAt)
  ) {
    return null;
  }

  const expiry = Date.parse(expiresAt);
  if (!Number.isFinite(expiry) || expiry <= Date.now()) {
    return null;
  }

  return {
    user: { userId, email, firstName, lastName, roles: [...roles] },
    token,
    expiresAt: expiry,
  };
}
