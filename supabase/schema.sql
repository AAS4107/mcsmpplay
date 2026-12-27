-- Supabase → SQL Editor'e yapıştırıp çalıştır. Tekrar çalıştırmak güvenlidir.
-- Parolalar Supabase Auth (auth.users) içinde karma (hash) olarak tutulur; ayrı parola sütunu açmayın.

create table if not exists public.profiles (
  id uuid primary key references auth.users (id) on delete cascade,
  created_at timestamptz not null default now()
);

alter table public.profiles enable row level security;

drop policy if exists "kendi profilini gor" on public.profiles;
create policy "kendi profilini gor" on public.profiles
  for select to authenticated using ((select auth.uid()) = id);

create or replace function public.handle_new_user() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  insert into public.profiles (id) values (new.id) on conflict (id) do nothing;
  return new;
end $$;

revoke execute on function public.handle_new_user() from public, anon, authenticated;

drop trigger if exists on_auth_user_created on auth.users;
create trigger on_auth_user_created after insert on auth.users
  for each row execute function public.handle_new_user();

-- Bu dosyadan önce kayıt olmuş kullanıcılar
insert into public.profiles (id) select id from auth.users on conflict (id) do nothing;
