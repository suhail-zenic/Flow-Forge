import { useState } from 'react';
import { AlertCircle, AlertTriangle, Check, Copy, Trash2 } from 'lucide-react';
import type { NodeDescriptor, NodeField, ValidationIssue } from '../api/types';
import { NodeIcon } from '../components/ui';
import type { FlowNode } from './context';

interface Props {
  node: FlowNode | null;
  descriptor?: NodeDescriptor;
  otherNodeIds: string[];
  onNodeChange: (id: string, patch: { label?: string; config?: Record<string, string | null> }) => void;
  onDelete: (id: string) => void;
  workflow: { id: string; name: string; description: string; triggerType?: string };
  onWorkflowChange: (patch: { name?: string; description?: string }) => void;
  issues: ValidationIssue[];
  onSelectNode: (id: string) => void;
}

export default function Inspector(props: Props) {
  return <aside className="inspector">{props.node ? <NodeSettings {...props} node={props.node} /> : <WorkflowSettings {...props} />}</aside>;
}

function NodeSettings({ node, descriptor, otherNodeIds, onNodeChange, onDelete, issues }: Props & { node: FlowNode }) {
  const config = node.data.config;
  const nodeIssues = issues.filter((i) => i.nodeId === node.id);
  const setField = (key: string, value: string) => onNodeChange(node.id, { config: { ...config, [key]: value } });

  return (
    <div className="inspector-body">
      <div className="inspector-head">
        <span className="palette-icon lg" style={{ background: `${descriptor?.color}22`, color: descriptor?.color }}>
          <NodeIcon name={descriptor?.icon} size={18} />
        </span>
        <div>
          <h3>{descriptor?.displayName ?? node.data.nodeType}</h3>
          <p className="text-muted small">{descriptor?.description}</p>
        </div>
      </div>

      {nodeIssues.length > 0 && <IssueList issues={nodeIssues} />}

      <label className="field">
        <span>Label</span>
        <input value={node.data.label} onChange={(e) => onNodeChange(node.id, { label: e.target.value })} />
      </label>

      <div className="field">
        <span>Reference this node's output as</span>
        <CopyChip text={`{{ ${node.id}.… }}`} copyText={`{{ ${node.id} }}`} />
      </div>

      {descriptor?.fields.map((field) => (
        <ConfigField key={field.key} field={field} value={config[field.key] ?? ''} onChange={(v) => setField(field.key, v)} />
      ))}

      {descriptor?.category !== 'trigger' && (
        <div className="field">
          <span>Available data</span>
          <div className="chips">
            {['trigger', ...otherNodeIds].map((id) => (
              <CopyChip key={id} text={id} copyText={`{{ ${id} }}`} />
            ))}
          </div>
          <small className="text-muted">Click to copy, then append a path, e.g. {'{{ trigger.customer }}'}.</small>
        </div>
      )}

      <button className="btn btn-danger-ghost" onClick={() => onDelete(node.id)}>
        <Trash2 size={14} /> Delete node
      </button>
    </div>
  );
}

function ConfigField({ field, value, onChange }: { field: NodeField; value: string; onChange: (value: string) => void }) {
  const jsonError = field.kind === 'json' && value.trim() ? jsonProblem(value) : null;

  let input;
  switch (field.kind) {
    case 'select':
      input = (
        <select value={value} onChange={(e) => onChange(e.target.value)}>
          {field.options?.map((o) => (
            <option key={o} value={o}>
              {o.replaceAll('_', ' ')}
            </option>
          ))}
        </select>
      );
      break;
    case 'textArea':
    case 'json':
      input = (
        <textarea
          className={field.kind === 'json' ? 'mono' : undefined}
          rows={field.kind === 'json' ? 7 : 4}
          value={value}
          placeholder={field.placeholder ?? undefined}
          spellCheck={false}
          onChange={(e) => onChange(e.target.value)}
        />
      );
      break;
    default:
      input = (
        <input
          type={field.kind === 'secret' ? 'password' : field.kind === 'number' ? 'number' : 'text'}
          value={value}
          placeholder={field.placeholder ?? undefined}
          onChange={(e) => onChange(e.target.value)}
        />
      );
  }

  return (
    <label className="field">
      <span>
        {field.label}
        {field.required && <em className="required">*</em>}
        {field.kind === 'json' && value.trim() && (
          <em className={jsonError ? 'json-bad' : 'json-ok'}>{jsonError ? 'invalid JSON' : 'valid JSON'}</em>
        )}
      </span>
      {input}
      {field.help && <small className="text-muted">{field.help}</small>}
    </label>
  );
}

function WorkflowSettings({ workflow, onWorkflowChange, issues, onSelectNode }: Props) {
  const hookUrl = `${window.location.origin}/api/hooks/${workflow.id}`;

  return (
    <div className="inspector-body">
      <h3>Workflow settings</h3>
      <p className="text-muted small">Select a node to configure it. Drag nodes from the left, and connect handles to build the flow.</p>

      <label className="field">
        <span>Name</span>
        <input value={workflow.name} onChange={(e) => onWorkflowChange({ name: e.target.value })} />
      </label>
      <label className="field">
        <span>Description</span>
        <textarea rows={3} value={workflow.description} onChange={(e) => onWorkflowChange({ description: e.target.value })} />
      </label>

      {workflow.triggerType === 'trigger.webhook' && (
        <div className="field">
          <span>Webhook URL</span>
          <CopyChip text={hookUrl} copyText={hookUrl} wide />
          <pre className="code-block">{`curl -X POST ${hookUrl} \\\n  -H "Content-Type: application/json" \\\n  -d '{"severity":"critical","service":"api"}'`}</pre>
          <small className="text-muted">The workflow must be active to accept webhooks (60 requests/min).</small>
        </div>
      )}

      <div className="field">
        <span>Validation</span>
        {issues.length === 0 ? (
          <div className="ok-box">
            <Check size={14} /> No problems found
          </div>
        ) : (
          <IssueList issues={issues} onSelectNode={onSelectNode} />
        )}
      </div>

      <div className="field">
        <span>Template cheatsheet</span>
        <ul className="cheatsheet">
          <li><code>{'{{ trigger.email }}'}</code> trigger payload</li>
          <li><code>{'{{ http_1.body.items[0].id }}'}</code> nested paths</li>
          <li><code>{'{{ http_1.body.items.length }}'}</code> array length</li>
          <li><code>{'{{ $now }}'}</code> / <code>{'{{ $uuid }}'}</code> built-ins</li>
        </ul>
      </div>
    </div>
  );
}

function IssueList({ issues, onSelectNode }: { issues: ValidationIssue[]; onSelectNode?: (id: string) => void }) {
  return (
    <ul className="issues">
      {issues.map((issue, i) => (
        <li
          key={i}
          className={`issue issue-${issue.severity} ${issue.nodeId && onSelectNode ? 'clickable' : ''}`}
          onClick={() => issue.nodeId && onSelectNode?.(issue.nodeId)}
        >
          {issue.severity === 'error' ? <AlertCircle size={14} /> : <AlertTriangle size={14} />}
          <span>{issue.message}</span>
        </li>
      ))}
    </ul>
  );
}

function CopyChip({ text, copyText, wide }: { text: string; copyText: string; wide?: boolean }) {
  const [copied, setCopied] = useState(false);
  const copy = async () => {
    await navigator.clipboard.writeText(copyText);
    setCopied(true);
    setTimeout(() => setCopied(false), 1200);
  };
  return (
    <button type="button" className={`chip ${wide ? 'chip-wide' : ''}`} onClick={copy} title="Copy">
      <code>{text}</code>
      {copied ? <Check size={12} /> : <Copy size={12} />}
    </button>
  );
}

function jsonProblem(text: string): string | null {
  try {
    JSON.parse(text);
    return null;
  } catch (e) {
    return (e as Error).message;
  }
}
