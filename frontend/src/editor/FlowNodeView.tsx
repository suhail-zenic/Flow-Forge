import { memo, type CSSProperties } from 'react';
import { Handle, Position, type NodeProps } from '@xyflow/react';
import { AlertTriangle } from 'lucide-react';
import { NodeIcon, StatusIcon } from '../components/ui';
import { useEditorContext, type FlowNode } from './context';

function FlowNodeView({ id, data, selected }: NodeProps<FlowNode>) {
  const { descriptors, statuses, issues } = useEditorContext();
  const descriptor = descriptors[data.nodeType];
  const status = statuses[id];
  const nodeIssues = issues[id];
  const isTrigger = descriptor?.category === 'trigger';
  const outputs = descriptor?.outputs;

  const classes = ['ff-node', selected && 'selected', status && `status-${status}`, nodeIssues && 'has-issues']
    .filter(Boolean)
    .join(' ');

  return (
    <div className={classes} style={{ '--accent': descriptor?.color ?? '#64748b' } as CSSProperties}>
      {!isTrigger && <Handle type="target" position={Position.Left} className="ff-handle" />}

      <div className="ff-node-icon">
        <NodeIcon name={descriptor?.icon} size={18} />
      </div>
      <div className="ff-node-body">
        <div className="ff-node-title">{data.label || descriptor?.displayName || data.nodeType}</div>
        <div className="ff-node-sub">
          {isTrigger ? 'Trigger' : descriptor?.displayName} · <code>{id}</code>
        </div>
      </div>

      <div className="ff-node-state">
        {nodeIssues && !status && (
          <span title={nodeIssues.join('\n')}>
            <AlertTriangle size={15} className="text-warning" />
          </span>
        )}
        {status && <StatusIcon status={status} size={16} />}
      </div>

      {outputs?.length ? (
        outputs.map((output, i) => {
          const top = `${((i + 1) * 100) / (outputs.length + 1)}%`;
          return (
            <div key={output}>
              <Handle id={output} type="source" position={Position.Right} className={`ff-handle ff-handle-${output}`} style={{ top }} />
              <span className={`ff-handle-label ff-handle-label-${output}`} style={{ top }}>
                {output}
              </span>
            </div>
          );
        })
      ) : (
        <Handle type="source" position={Position.Right} className="ff-handle" />
      )}
    </div>
  );
}

export default memo(FlowNodeView);
