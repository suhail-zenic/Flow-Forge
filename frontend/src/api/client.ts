import type {
  Execution,
  ExecutionDetail,
  NodeDescriptor,
  SaveWorkflowRequest,
  Stats,
  ValidationIssue,
  ValidationResult,
  Workflow,
  WorkflowDefinition,
  WorkflowSummary,
} from './types';

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
    public readonly issues: ValidationIssue[] = [],
  ) {
    super(message);
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    headers: { 'Content-Type': 'application/json', ...init?.headers },
  });

  if (!response.ok) {
    const body = await response.json().catch(() => null);
    const issues: ValidationIssue[] = body?.issues ?? [];
    const message =
      issues.find((i) => i.severity === 'error')?.message ??
      (typeof body === 'string' ? body : body?.title) ??
      `Request failed (${response.status})`;
    throw new ApiError(response.status, message, issues);
  }

  return response.status === 204 ? (undefined as T) : ((await response.json()) as T);
}

const json = (body: unknown) => JSON.stringify(body);

export const api = {
  nodes: () => request<NodeDescriptor[]>('/api/nodes'),
  stats: () => request<Stats>('/api/stats'),

  workflows: () => request<WorkflowSummary[]>('/api/workflows'),
  workflow: (id: string) => request<Workflow>(`/api/workflows/${id}`),
  createWorkflow: (body: SaveWorkflowRequest) => request<Workflow>('/api/workflows', { method: 'POST', body: json(body) }),
  updateWorkflow: (id: string, body: SaveWorkflowRequest) =>
    request<Workflow>(`/api/workflows/${id}`, { method: 'PUT', body: json(body) }),
  deleteWorkflow: (id: string) => request<void>(`/api/workflows/${id}`, { method: 'DELETE' }),
  duplicateWorkflow: (id: string) => request<Workflow>(`/api/workflows/${id}/duplicate`, { method: 'POST' }),
  validate: (definition: WorkflowDefinition) =>
    request<ValidationResult>('/api/workflows/validate', { method: 'POST', body: json(definition) }),
  run: (id: string, payload?: unknown) =>
    request<{ executionId: string }>(`/api/workflows/${id}/run`, {
      method: 'POST',
      body: payload === undefined ? undefined : json(payload),
    }),

  workflowExecutions: (id: string) => request<Execution[]>(`/api/workflows/${id}/executions`),
  recentExecutions: (limit = 12) => request<Execution[]>(`/api/executions?limit=${limit}`),
  execution: (id: string) => request<ExecutionDetail>(`/api/executions/${id}`),
};
