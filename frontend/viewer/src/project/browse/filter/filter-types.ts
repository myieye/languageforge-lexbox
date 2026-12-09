import type {WritingSystemSelection} from '$project/data';

export type SelectedField = {
  id: string;
  ws: WritingSystemSelection;
};

export type MissingOption = {
  id: string;
  label: string;
};

export type CommentFilter = 'any' | 'unread' | 'unresolved';
