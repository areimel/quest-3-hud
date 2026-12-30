export interface InvokeSpec<A extends unknown[], R> { kind: "invoke"; _t?: (...a: A) => R }
/** Main -> renderer push. */
export interface EventSpec<P> { kind: "event"; _t?: (p: P) => void }

export const invoke = <A extends unknown[], R>(): InvokeSpec<A, R> => ({ kind: "invoke" });
export const event = <P = void>(): EventSpec<P> => ({ kind: "event" });
