import { useMemo, useState, type DragEvent } from 'react';
import { Search } from 'lucide-react';
import type { NodeCategory, NodeDescriptor } from '../api/types';
import { NodeIcon } from '../components/ui';

export const DRAG_MIME = 'application/x-flowforge-node';

const sections: { category: NodeCategory; title: string }[] = [
  { category: 'trigger', title: 'Triggers' },
  { category: 'action', title: 'Actions' },
  { category: 'logic', title: 'Logic' },
];

interface Props {
  descriptors: NodeDescriptor[];
  onAdd: (type: string) => void;
}

/** Node catalog. Drag an item onto the canvas, or click it to drop it in the middle. */
export default function Palette({ descriptors, onAdd }: Props) {
  const [query, setQuery] = useState('');

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    return q
      ? descriptors.filter((d) => `${d.displayName} ${d.description}`.toLowerCase().includes(q))
      : descriptors;
  }, [descriptors, query]);

  const onDragStart = (event: DragEvent, type: string) => {
    event.dataTransfer.setData(DRAG_MIME, type);
    event.dataTransfer.effectAllowed = 'move';
  };

  return (
    <aside className="palette">
      <div className="search">
        <Search size={14} />
        <input placeholder="Search nodes…" value={query} onChange={(e) => setQuery(e.target.value)} />
      </div>

      {sections.map(({ category, title }) => {
        const items = filtered.filter((d) => d.category === category);
        if (items.length === 0) return null;
        return (
          <div key={category} className="palette-section">
            <h4>{title}</h4>
            {items.map((d) => (
              <button
                key={d.type}
                className="palette-item"
                draggable
                onDragStart={(e) => onDragStart(e, d.type)}
                onClick={() => onAdd(d.type)}
                title={d.description}
              >
                <span className="palette-icon" style={{ background: `${d.color}22`, color: d.color }}>
                  <NodeIcon name={d.icon} size={15} />
                </span>
                <span className="palette-text">
                  <span className="palette-name">{d.displayName}</span>
                  <span className="palette-desc">{d.description}</span>
                </span>
              </button>
            ))}
          </div>
        );
      })}
    </aside>
  );
}
