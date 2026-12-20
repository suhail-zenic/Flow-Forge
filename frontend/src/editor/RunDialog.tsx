import { useState } from 'react';
import { Play, X } from 'lucide-react';

interface Props {
  initialPayload: string;
  onRun: (payload: unknown) => void;
  onClose: () => void;
}

/** Lets the user edit the trigger payload before a manual run. */
export default function RunDialog({ initialPayload, onRun, onClose }: Props) {
  const [text, setText] = useState(initialPayload);
  let error: string | null = null;
  let parsed: unknown = undefined;
  try {
    parsed = text.trim() ? JSON.parse(text) : undefined;
  } catch (e) {
    error = (e as Error).message;
  }

  return (
    <div className="modal-backdrop" onMouseDown={onClose}>
      <div className="modal" onMouseDown={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <h3>Run workflow</h3>
          <button className="icon-btn" onClick={onClose}>
            <X size={16} />
          </button>
        </div>
        <p className="text-muted small">
          This JSON becomes <code>{'{{ trigger }}'}</code>. Leave it empty to use the trigger's default payload.
        </p>
        <textarea
          className="mono"
          rows={10}
          value={text}
          spellCheck={false}
          autoFocus
          onChange={(e) => setText(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && !error) onRun(parsed);
          }}
        />
        {error && <div className="error-box small">{error}</div>}
        <div className="modal-actions">
          <span className="text-muted small">Ctrl + Enter to run</span>
          <button className="btn" onClick={onClose}>
            Cancel
          </button>
          <button className="btn btn-run" disabled={!!error} onClick={() => onRun(parsed)}>
            <Play size={14} /> Run now
          </button>
        </div>
      </div>
    </div>
  );
}
