import { Sidebar } from "@/components/Sidebar";
import { getCurrentUser } from "@/lib/api";

// Everything behind the login. Loading the current user here also validates the
// session on every navigation: an ended one redirects to /login (see apiFetch).
export default async function AppLayout({ children }: LayoutProps<"/">) {
  const user = await getCurrentUser();

  return (
    <div className="flex min-h-screen">
      <Sidebar user={user} />
      <div className="flex min-w-0 flex-1 flex-col pt-14 lg:pt-0">
        <main className="mx-auto w-full max-w-[1280px] flex-1 px-4 py-6 md:px-6 lg:px-8 lg:py-8">{children}</main>
      </div>
    </div>
  );
}
