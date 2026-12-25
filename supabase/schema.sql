-- Parolalar Supabase Auth (auth.users) içinde karma (hash) olarak tutulur; ayrı parola tablosu açmayın.
-- Bu dosya isteğe bağlı bir profil tablosu kurar.
create table if not exists public.profiles (
  id uuid primary key references auth.users (id) on delete cascade,
  created_at timestamptz not null default now()
);
alter table public.profiles enable row level security;
create policy "kendi profilini gor" on public.profiles for select using (auth.uid() = id);

create or replace function public.handle_new_user() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  insert into public.profiles (id) values (new.id);
  return new;
end $$;
create trigger on_auth_user_created after insert on auth.users
for each row execute function public.handle_new_user();
