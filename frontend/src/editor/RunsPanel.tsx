import { useState } from 'react';
import { ChevronDown, ChevronRight, ChevronUp, History } from 'lucide-react';
import type { Execution, NodeDescriptor, Step } from '../api/types';
import { NodeIcon, StatusBadge, StatusIcon } from '../components/ui';
import { duration, prettyJson, timeAgo } from '../lib/format';

interface Props {
  open: boolean;
  onToggle: () => void;
  executions: Execution[];
  selectedId: string | null;
  onSelect: (id: string) => void;
  steps: Step[];
  input: unknown;
  descriptors: Record<string, NodeDescriptor>;
  onFocusNode: (nodeId: string) => void;
}

/** Bottom drawer: run history on the left, a step-by-step trace of the selected run on the right. */
export default function RunsPanel({ open, onToggle, executions, selectedId, onSelect, steps, input, descriptors, onFocusNode }: Props) {
  const selected = executions.find((e) => e.id === selectedId);

  return (
    <section className={`runs ${open ? 'open' : ''}`}>
      <button className="runs-bar" onClick={onToggle}>
        <History size={14} />
        <strong>Executions</strong>
        <span className="text-muted">
          {executions.length} run{executions.length === 1 ? '' : 's'}
        </span>
        {selected && (
          <span className="runs-bar-current">
            <StatusIcon status={selected.status} /> selected run · {timeAgo(selected.createdAt)}
          </span>
        )}
        <span className="spacer" />
        {open ? <ChevronDown size={16} /> : <ChevronUp size={16} />}
      </button>

      {open && (
        <div className="runs-body">
          <ul className="runs-list">
            {executions.length === 0 && <li className="text-muted empty">No runs yet. Press Run to try it.</li>}
            {executions.map((e) => (
              <li key={e.id} className={e.id === selectedId ? 'active' : ''} onClick={() => onSelect(e.id)}>
                <StatusIcon status={e.status} />
                <div>
                  <div className="runs-list-title">
                    {timeAgo(e.createdAt)} <span className="tag">{e.trigger}</span>
                  </div>
                  <div className="text-muted small">{e.status === 'running' || e.status === 'queued' ? e.status + '…' : duration(e.durationMs)}</div>
                </div>
              </li>
            ))}
          </ul>

          <div className="trace">
            {!selected ? (
              <div className="center-fill text-muted">Select a run to inspect each step.</div>
            ) : (
              <>
                <div className="trace-head">
                  <StatusBadge status={selected.status} />
                  <span className="text-muted">
                    {new Date(selected.createdAt).toLocaleString()} · {selected.trigger} · {duration(selected.durationMs)}
                  </span>
                </div>
                {selected.error && <div className="error-box">{selected.error}</div>}
                {input !== undefined && input !== null && <JsonBlock title="Trigger payload" value={input} />}
                <ol className="steps">
                  {steps.map((step) => (
                    <StepRow key={step.id} step={step} descriptor={descriptors[step.nodeType]} onFocusNode={onFocusNode} />
                  ))}
                  {steps.length === 0 && <li className="text-muted empty">Waiting for the first step…</li>}
                </ol>
              </>
            )}
          </div>
        </div>
      )}
    </section>
  );
}

function StepRow({ step, descriptor, onFocusNode }: { step: Step; descriptor?: NodeDescriptor; onFocusNode: (id: string) => void }) {
  const [expanded, setExpanded] = useState(step.status === 'failed');
  const hasDetails = step.status !== 'skipped';

  return (
    <li className={`step step-${step.status}`}>
      <div className="step-row" onClick={() => hasDetails && setExpanded(!expanded)}>
        {hasDetails ? expanded ? <ChevronDown size={14} /> : <ChevronRight size={14} /> : <span style={{ width: 14 }} />}
        <StatusIcon status={step.status} />
        <span className="step-icon" style={{ color: descriptor?.color }}>
          <NodeIcon name={descriptor?.icon} size={14} />
        </span>
        <span className="step-label">{step.label || step.nodeId}</span>
        <button
          className="link-btn"
          onClick={(e) => {
            e.stopPropagation();
            onFocusNode(step.nodeId);
          }}
        >
          {step.nodeId}
        </button>
        <span className="spacer" />
        <span className="text-muted small">{step.status === 'skipped' ? 'skipped (branch not taken)' : duration(step.durationMs)}</span>
      </div>

      {expanded && hasDetails && (
        <div className="step-details">
          {step.error && <div className="error-box">{step.error}</div>}
          {step.logs.length > 0 && (
            <div className="logs">
              {step.logs.map((line, i) => (
                <div key={i}>{line}</div>
              ))}
            </div>
          )}
          {step.output !== undefined && step.output !== null && <JsonBlock title="Output" value={step.output} />}
        </div>
      )}
    </li>
  );
}

function JsonBlock({ title, value }: { title: string; value: unknown }) {
  return (
    <details className="json-block" open>
      <summary>{title}</summary>
      <pre>{prettyJson(value)}</pre>
    </details>
  );
}
