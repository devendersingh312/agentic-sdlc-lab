export interface AuthProblem {
  type: string;
  title: string;
  status: number;
  code: string;
  detail?: string;
  errors?: Record<string, string[]>;
}

export class AuthApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly problem?: AuthProblem,
    public readonly retryAfter?: number,
  ) {
    super(problem?.detail ?? problem?.title ?? 'The request could not be completed.');
    this.name = 'AuthApiError';
  }
}

type AuthPath = `/api/auth/${string}`;

let requestToken: Promise<string> | undefined;

export async function getAuth<T>(path: AuthPath, signal?: AbortSignal): Promise<T> {
  const response = await send(path, { signal });
  return (await response.json()) as T;
}

export async function postAuth<T>(
  path: AuthPath,
  body?: unknown,
  signal?: AbortSignal,
): Promise<T | undefined> {
  const headers = new Headers({ 'X-CSRF-Token': await getRequestToken() });
  if (body !== undefined) {
    headers.set('Content-Type', 'application/json');
  }

  const response = await send(path, {
    method: 'POST',
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
    signal,
  });
  if (path === '/api/auth/sign-in' || path === '/api/auth/sign-out') {
    // Acquire a token for the new identity before the next POST.
    requestToken = undefined;
  }
  return response.status === 204 ? undefined : ((await response.json()) as T);
}

async function getRequestToken(): Promise<string> {
  const pending = (requestToken ??= getAuth<{ requestToken: string }>('/api/auth/antiforgery')
    .then(({ requestToken: token }) => token));
  try {
    return await pending;
  } catch (error) {
    if (requestToken === pending) {
      requestToken = undefined;
    }
    throw error;
  }
}

async function send(path: AuthPath, init: RequestInit): Promise<Response> {
  const response = await fetch(path, { ...init, credentials: 'same-origin', cache: 'no-store' });
  if (response.ok) {
    return response;
  }

  const contentType = response.headers.get('content-type');
  const problem = contentType?.includes('application/problem+json')
    ? ((await response.json()) as AuthProblem)
    : undefined;
  if (
    problem?.code === 'ANTIFORGERY_INVALID' ||
    problem?.code === 'SESSION_ENDED' ||
    problem?.code === 'SIGN_IN_REQUIRED'
  ) {
    requestToken = undefined;
  }

  const retryAfter = response.headers.get('retry-after');
  throw new AuthApiError(response.status, problem, retryAfter === null ? undefined : Number(retryAfter));
}
