# OpenFlowErp Frontend

React + TypeScript + Vite administration dashboard for OpenFlowErp.

## Prerequisites

- **Node.js 20+** and **npm 10+**
- Running OpenFlowErp API backend (`src/OpenFlowErp.Api`)

## Local Development

1. Copy `.env.example` to `.env.local` (never place secrets in `VITE_*` variables):

```bash
cp .env.example .env.local
```

2. Install dependencies and start Vite:

```bash
npm install
npm run dev
```

The dev server runs on `http://localhost:5173`. `src/OpenFlowErp.Api/appsettings.Development.json` already allows `http://localhost:5173` and `http://localhost:3000` in `Cors:AllowedOrigins`.

## Testing & Production Build

```bash
npm test
npm run build
```

For production deployments, configure `Cors__AllowedOrigins__0=https://your-frontend-origin` on the backend API and set `VITE_API_BASE_URL` at build time.
