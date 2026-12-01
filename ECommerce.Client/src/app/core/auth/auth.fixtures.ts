import { AuthResponseDto } from './auth.models';

export function authFixture(
  roles: readonly string[] = ['Customer'],
  token = 'fixture.session.signature',
  expiresAt = new Date(Date.now() + 60_000).toISOString(),
): AuthResponseDto {
  return {
    userId: 4,
    email: 'shopper@example.test',
    firstName: 'Test',
    lastName: 'Customer',
    roles,
    token,
    expiresAt,
  };
}
