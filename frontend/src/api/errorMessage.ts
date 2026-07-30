import { ApiError } from './http';

/**
 * The sentence to show a person for a failed request.
 *
 * The API answers with RFC 9457 problem details, so an `ApiError` already carries a message
 * written for a reader. Anything else is a transport failure, and its message is about
 * `fetch` rather than about the user's work, so it is replaced.
 */
export function toMessage(error: unknown): string {
  if (error instanceof ApiError) {
    return error.message;
  }

  return 'Could not reach the server. Please try again.';
}
