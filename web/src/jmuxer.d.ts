/** Types for the vendored jmuxer build in src/vendor (the npm package cannot be bundled as-is: it requires Node's "stream"). */
declare module '*/vendor/jmuxer.min.js' {
  export interface JMuxerOptions {
    node: HTMLVideoElement | string;
    mode?: 'video' | 'audio' | 'both';
    flushingTime?: number;
    fps?: number;
    debug?: boolean;
    clearBuffer?: boolean;
    onError?: (error: unknown) => void;
  }

  export default class JMuxer {
    constructor(options: JMuxerOptions);
    feed(data: { video?: Uint8Array; audio?: Uint8Array; duration?: number }): void;
    destroy(): void;
  }
}
