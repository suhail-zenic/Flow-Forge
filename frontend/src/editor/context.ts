import { createContext, useContext } from 'react';
import type { Node } from '@xyflow/react';
import type { NodeDescriptor, StepStatus } from '../api/types';

export type FlowNodeData = {
  nodeType: string;
  label: string;
  config: Record<string, string | null>;
};

export type FlowNode = Node<FlowNodeData, 'flow'>;

/**
 * Editor-wide state that canvas nodes read: node descriptors, the live status of each node in the
 * selected run, and validation messages. It lives in context so a run updating doesn't rewrite the node list.
 */
export interface EditorContextValue {
  descriptors: Record<string, NodeDescriptor>;
  statuses: Record<string, StepStatus>;
  issues: Record<string, string[]>;
}

export const EditorContext = createContext<EditorContextValue>({ descriptors: {}, statuses: {}, issues: {} });

export const useEditorContext = () => useContext(EditorContext);

/** Generates readable ids like http_1, condition_2: they are what users type in templates. */
export function nextNodeId(type: string, existing: Iterable<string>): string {
  const base = type.split('.').pop()!.replace(/[^a-z0-9]/gi, '');
  const taken = new Set(existing);
  let n = 1;
  while (taken.has(`${base}_${n}`)) n++;
  return `${base}_${n}`;
}

export function defaultConfig(descriptor: NodeDescriptor): Record<string, string | null> {
  return Object.fromEntries(descriptor.fields.filter((f) => f.default != null).map((f) => [f.key, f.default!]));
}
