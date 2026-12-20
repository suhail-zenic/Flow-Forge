export type NodeCategory = 'trigger' | 'action' | 'logic';
export type FieldKind = 'text' | 'textArea' | 'number' | 'select' | 'json' | 'secret';

export interface NodeField {
  key: string;
  label: string;
  kind: FieldKind;
  required: boolean;
  default?: string | null;
  placeholder?: string | null;
  help?: string | null;
  options?: string[] | null;
}

export interface NodeDescriptor {
  type: string;
  displayName: string;
  category: NodeCategory;
  description: string;
  icon: string;
  color: string;
  fields: NodeField[];
  outputs?: string[] | null;
}

export interface NodeDefinition {
  id: string;
  type: string;
  label?: string | null;
  config: Record<string, string | null>;
  position: { x: number; y: number };
}

export interface EdgeDefinition {
  id: string;
  source: string;
  target: string;
  sourceHandle?: string | null;
}

export interface WorkflowDefinition {
  nodes: NodeDefinition[];
  edges: EdgeDefinition[];
}

export interface Workflow {
  id: string;
  name: string;
  description?: string | null;
  isActive: boolean;
  definition: WorkflowDefinition;
  createdAt: string;
  updatedAt: string;
}

export type ExecutionStatus = 'queued' | 'running' | 'succeeded' | 'failed';
export type StepStatus = 'running' | 'succeeded' | 'failed' | 'skipped';

export interface WorkflowSummary {
  id: string;
  name: string;
  description?: string | null;
  isActive: boolean;
  triggerType?: string | null;
  nodeCount: number;
  updatedAt: string;
  runCount: number;
  lastStatus?: ExecutionStatus | null;
  lastRunAt?: string | null;
}

export interface Execution {
  id: string;
  workflowId: string;
  workflowName?: string | null;
  trigger: string;
  status: ExecutionStatus;
  createdAt: string;
  startedAt?: string | null;
  finishedAt?: string | null;
  durationMs?: number | null;
  error?: string | null;
}

export interface Step {
  id: string;
  executionId: string;
  order: number;
  nodeId: string;
  nodeType: string;
  label?: string | null;
  status: StepStatus;
  startedAt: string;
  finishedAt?: string | null;
  durationMs?: number | null;
  output?: unknown;
  error?: string | null;
  logs: string[];
}

export interface ExecutionDetail {
  execution: Execution;
  input?: unknown;
  steps: Step[];
}

export interface ValidationIssue {
  severity: 'error' | 'warning';
  message: string;
  nodeId?: string | null;
}

export interface ValidationResult {
  isValid: boolean;
  issues: ValidationIssue[];
}

export interface Stats {
  workflows: number;
  activeWorkflows: number;
  executions: number;
  succeeded: number;
  failed: number;
  successRate: number;
  avgDurationMs?: number | null;
  daily: { date: string; succeeded: number; failed: number }[];
}

export interface SaveWorkflowRequest {
  name: string;
  description?: string | null;
  isActive: boolean;
  definition: WorkflowDefinition;
}
