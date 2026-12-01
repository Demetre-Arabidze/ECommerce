import { HttpErrorResponse } from '@angular/common/http';
import { normalizeHttpError } from './api-error';

describe('normalizeHttpError', () => {
  it('uses the message from the Pascal-case middleware response', () => {
    const error = new HttpErrorResponse({
      status: 409,
      error: { Success: false, Message: 'Stock changed.', Data: null, Errors: null },
    });

    expect(normalizeHttpError(error)).toEqual({
      status: 409,
      message: 'Stock changed.',
      fieldErrors: {},
    });
  });

  it('preserves field errors from an ASP.NET Core validation problem', () => {
    const fieldErrors = { Quantity: ['The field Quantity must be greater than zero.'] };
    const error = new HttpErrorResponse({
      status: 400,
      error: { title: 'One or more validation errors occurred.', errors: fieldErrors },
    });

    expect(normalizeHttpError(error)).toEqual({
      status: 400,
      message: 'One or more validation errors occurred.',
      fieldErrors,
    });
  });

  it('retains the HTTP status when the response has an empty body', () => {
    const error = new HttpErrorResponse({ status: 403, error: null });

    expect(normalizeHttpError(error)).toEqual({
      status: 403,
      message: 'The API request failed (HTTP 403).',
      fieldErrors: {},
    });
  });

  it('reports a connectivity failure when the browser returns no HTTP status', () => {
    const error = new HttpErrorResponse({ status: 0 });

    expect(normalizeHttpError(error)).toMatchObject({
      status: 0,
      message: expect.stringContaining('The API could not be reached.'),
    });
  });
});
