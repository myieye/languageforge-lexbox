import {connect, createServer, type AddressInfo, type Server, type Socket} from 'node:net';

/** Forwards a local port to a server, so a test can drop the connection the way a network does. */
export class CuttableProxy {
  private readonly sockets = new Set<Socket>();
  private isCut = false;
  private readonly server: Server;

  constructor(targetUrl: string) {
    const target = new URL(targetUrl);
    this.server = createServer(client => {
      if (this.isCut) return client.destroy();
      const upstream = connect(Number(target.port), target.hostname);
      client.pipe(upstream).pipe(client);
      for (const socket of [client, upstream]) {
        this.sockets.add(socket);
        socket.on('error', () => undefined);
        socket.on('close', () => {
          this.sockets.delete(socket);
          client.destroy();
          upstream.destroy();
        });
      }
    });
  }

  /** Returns the url to open instead of the target's. */
  async start(): Promise<string> {
    await new Promise<void>((resolve, reject) => {
      this.server.once('error', reject);
      this.server.listen(0, '127.0.0.1', resolve);
    });
    return `http://127.0.0.1:${this.port}`;
  }

  get port(): number {
    return (this.server.address() as AddressInfo).port;
  }

  cut() {
    this.isCut = true;
    this.sockets.forEach(socket => socket.destroy());
  }

  restore() {
    this.isCut = false;
  }

  async stop() {
    this.cut();
    await new Promise(resolve => this.server.close(resolve));
  }
}
